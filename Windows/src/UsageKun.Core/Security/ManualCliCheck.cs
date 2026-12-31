namespace UsageKun.Core;

// Explicit one-use window. No timer, live store, previous reading or shared approval.
public sealed class ManualCliCheck : IDisposable
{
    public sealed record Result(string Code, UsageSnapshot? Quota = null);
    private enum Phase { File, Status, Quota, Finished }
    private int _phase;
    private readonly CancellationTokenSource _closed = new();
    private readonly Func<string> _file;
    private readonly Func<bool> _allowed;
    private readonly Func<bool, CancellationToken, Task<CliResult>> _run;

    public ManualCliCheck() : this(PinnedAntigravity.Check,
        () => OfficialAntigravityService.Eligible(new AppConfigStore().Load()), OfficialQuotaClient.RunOnceAsync) { }

    internal ManualCliCheck(Func<string> file, Func<bool> allowed, Func<bool, CancellationToken, Task<CliResult>> run)
    {
        _file = file;
        _allowed = allowed;
        _run = run;
    }

    private bool Claim(Phase next) => !_closed.IsCancellationRequested &&
        Interlocked.CompareExchange(ref _phase, (int)Phase.Finished, (int)next) == (int)next;

    public async Task<Result> VerifyFileAsync()
    {
        if (!Claim(Phase.File)) return new("D01");
        try
        {
            var code = await Task.Run(_file).ConfigureAwait(false);
            if (_closed.IsCancellationRequested) return new("D02");
            if (code == "V00") Volatile.Write(ref _phase, (int)Phase.Status);
            return new(code is "V00" or "V01" or "V02" or "V03" or "V04" or "V05" ? code : "V03");
        }
        catch { return new("V03"); }
    }

    public Task<Result> CheckStatusAsync(bool confirmed) => RequestAsync(Phase.Status, confirmed);
    public Task<Result> ReadQuotaAsync(bool confirmed) => RequestAsync(Phase.Quota, confirmed);

    private async Task<Result> RequestAsync(Phase step, bool confirmed)
    {
        if (!confirmed || !Claim(step)) return new("D01");
        try
        {
            bool status = step == Phase.Status;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var token = timeout.Token;
            var reply = await Task.Run(async () =>
            {
                if (!_allowed()) return new CliResult(CliFailure.Approval);
                token.ThrowIfCancellationRequested();
                return await _run(status, token).ConfigureAwait(false);
            }, token).WaitAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!_allowed()) return new("D00");
            if (reply.Failure != CliFailure.None)
                return new(reply.Failure switch
                {
                    CliFailure.Approval => "D00",
                    CliFailure.Untrusted or CliFailure.NotInstalled or CliFailure.Version => "D03",
                    CliFailure.Timeout => "D02",
                    CliFailure.Output => "D04",
                    CliFailure.Session when status => "S01",
                    _ => status ? "S02" : "Q02"
                });
            if (status)
            {
                Volatile.Write(ref _phase, (int)Phase.Quota);
                return new("S00");
            }
            var now = DateTimeOffset.UtcNow;
            var json = reply.Json ?? "";
            var (quota, code) = AntigravityCliQuota.Inspect(json, now);
            return _closed.IsCancellationRequested ? new("D02") : new(code, quota);
        }
        catch (OperationCanceledException) { return new("D02"); }
        catch { return new("D05"); }
    }

    public void Dispose()
    {
        _closed.Cancel();
        Interlocked.Exchange(ref _phase, (int)Phase.Finished);
    }
}
