import Foundation
import Combine
import os
import UsageKunCore

func expect(_ condition: @autoclosure () -> Bool, _ message: String) {
    if !condition() {
        FileHandle.standardError.write(Data("Check failed: \(message)\n".utf8))
        exit(1)
    }
}

@main
struct UsageKunCoreCheck {
    static func main() async {
        // Copies of this executable stand in for the Antigravity IDE and its hub.
        if CommandLine.arguments.contains("--fixture-ide") { runFixtureIDE() }
        if CommandLine.arguments.contains("--hub") { runFixtureHub() }

        expect([UsageStatus.ok, .critical, .warning, .error].max() == .error, "error should be most severe")

        let now = Date(timeIntervalSince1970: 1_800_000_000)
        let snapshots = await MockUsageService().snapshots(now: now)
        let providers = Set(snapshots.map(\.provider))

        expect(providers == [.claude, .codex], "mock service should return Claude and Codex")
        expect(snapshots.allSatisfy { $0.updatedAt == now }, "mock snapshots should use provided update date")

        let unknown = UsageSnapshot(
            provider: .claude,
            status: .unknown,
            used: nil,
            limit: nil,
            percent: nil,
            resetAt: nil,
            updatedAt: Date(),
            message: nil
        )

        expect(unknown.usedDisplay == "--", "unknown usage display should fallback")
        expect(unknown.percentDisplay == "--%", "unknown percent display should fallback")

        let legacyConfigJSON = """
        {
          "localLogEnabled": false,
          "retiredRemoteFlag": true,
          "retiredSourceName": "safari",
          "refreshIntervalMinutes": 10
        }
        """.data(using: .utf8)!
        let legacyConfig = try! JSONDecoder().decode(AppConfig.self, from: legacyConfigJSON)

        expect(legacyConfig.localLogEnabled == false, "legacy config values should decode")
        expect(legacyConfig.desktopWidgetEnabled == true, "desktop widget should default on for legacy config")
        expect(legacyConfig.launchAtLoginEnabled == true, "launch at login should default on for legacy config")
        expect(legacyConfig.menuBarShowsNumbers == false, "menu bar numbers should default off for legacy config")
        expect(legacyConfig.onboardingCompleted == false, "onboarding should default incomplete for legacy config")
        expect(legacyConfig.notificationsEnabled == false, "notifications should default off for legacy config")
        expect(legacyConfig.claudeOfficialUsageEnabled == false, "official Claude sync should default off for legacy config")
        expect(legacyConfig.codexOfficialUsageEnabled == false, "official Codex sync should default off for legacy config")
        expect(legacyConfig.claudePlanOverride == "auto", "Claude plan override should default to auto for legacy config")
        expect(legacyConfig.claudeProviderEnabled == true, "Claude provider should default visible for legacy config")
        expect(legacyConfig.codexProviderEnabled == true, "Codex provider should default visible for legacy config")

        await checkProviderVisibility(now: now)
        checkClaudePlanResolution()
        checkOfficialUsageParsers(now: now)
        checkWeeklySnapshot(now: now)
        await checkDynamicCodexWindows(now: now)
        checkMenuBarEntries(now: now)
        checkAntigravityConfiguration()
        checkAntigravityNaming()
        checkAntigravityConnectionRules()
        checkAntigravityLaunchDetails()
        await checkAntigravityDiscovery(now: now)
        checkAntigravityQuotas(now: now)
        await checkAntigravityProviderVisibility(now: now)
        await checkProviderToggleDuringRefresh(now: now)
        checkAntigravityMenuIsolation(now: now)
        checkAntigravityNotifications(now: now)
        checkOnboardingDetection()
        checkNotificationPlanner(now: now)
        await checkClaudeDedup(now: now)
        await checkClaudeCalibration(now: now)
        checkIncrementalLogReader()
        await checkLocalLogsReadOnlyNewRows(now: now)
        await checkRefreshKeepsMainThreadFree(now: now)
        await checkKeychainAnswers(now: now)
        await checkLateKeychainAnswer(now: now)
        await checkClaudeFallback(now: now)
        await checkClaudeFallbackWithoutLocalUse(now: now)
        await checkCalibrationNeedsTheSameWindow(now: now)
        await checkCodexFallback(now: now)
        await checkCodexIgnoresOtherLimits(now: now)
        checkNotificationsAfterUnknown(now: now)
        checkClaudePricing()

        if CommandLine.arguments.contains("--live") {
            await runLiveOfficialUsageCheck(now: Date())
        }

        if CommandLine.arguments.contains("--claude-estimate") {
            await runClaudeEstimate(now: Date())
        }

        if CommandLine.arguments.contains("--live-codex-composite") {
            await runLiveCodexCompositeCheck(now: Date())
        }

        if CommandLine.arguments.contains("--live-antigravity") {
            await runLiveAntigravityCheck(now: Date())
        }

        print("UsageKunCoreCheck passed")
    }

    @MainActor
    static func checkDynamicCodexWindows(now: Date) async {
        let week = "{\"used_percent\":29,\"limit_window_seconds\":604800}"
        let short = "{\"used_percent\":10,\"limit_window_seconds\":18000}"
        for (body, label, heading, weekly) in [
            ("\"primary_window\":\(week)", "1W", "Codex 1w", false),
            ("\"primary_window\":null,\"secondary_window\":\(week)", "1W", "Codex 1w", false),
            ("\"primary_window\":\(short)", "5H", "Codex 5h", false),
            ("\"primary_window\":\(short),\"secondary_window\":\(week)", "5H", "Codex 5h", true),
            ("\"primary_window\":\(week),\"secondary_window\":\(short)", "5H", "Codex 5h", true),
            ("\"primary_window\":{\"used_percent\":29}", "LIMIT", "Codex limit", false)
        ] {
            let data = Data("{\"rate_limit\":{\(body)}}".utf8)
            guard let reading = CLIOAuthUsageService.parseCodexWhamUsage(data: data, now: now) else {
                expect(false, "Codex window fixture must parse"); continue
            }
            let snapshot = CLIOAuthUsageService.makeSnapshot(provider: .codex, reading: reading,
                now: now, source: "fixture", detail: "fixture")
            expect(snapshot.primaryWindowLabel == label, "Codex label must match duration: \(label)")
            expect(snapshot.primaryMetricTitle == heading, "Codex popover heading should be \(heading)")
            expect((snapshot.weekly != nil) == weekly, "weekly-only must not duplicate its bar")
            expectClose(snapshot.percent, label == "5H" ? 90 : 71, "selected window quota must match label")
        }
        let home = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: home) }
        let sessions = home.appendingPathComponent(".codex/sessions")
        try! FileManager.default.createDirectory(at: sessions, withIntermediateDirectories: true)
        for slot in ["primary", "secondary"] {
            let log = "{\"timestamp\":\"2027-01-15T08:00:00Z\",\"payload\":{\"type\":\"token_count\",\"rate_limits\":{\"\(slot)\":{\"used_percent\":29,\"window_minutes\":10080,\"resets_at\":1900000000}}}}"
            try! log.write(to: sessions.appendingPathComponent("fixture.jsonl"), atomically: true, encoding: .utf8)
            let result = await LocalLogUsageService(home: home).snapshots(now: now)
            let codex = result.first { $0.provider == .codex }
            expect(codex?.primaryWindowLabel == "1W", "local weekly-only \(slot) must show 1W")
            expect(codex?.primaryMetricTitle == "Codex 1w", "local weekly-only quota needs a weekly heading")
            expectClose(codex?.percent, 71, "local weekly-only quota must be preserved")
            expect(codex?.localLabel == "Local log" && codex?.percentDisplay == "~71%", "a logged Codex value must be marked as local")
        }
    }

    @MainActor
    static func checkProviderVisibility(now: Date) async {
        let home = FileManager.default.temporaryDirectory
            .appendingPathComponent("UsageKunCoreCheck-\(UUID().uuidString)", isDirectory: true)
        defer {
            try? FileManager.default.removeItem(at: home)
        }
        try? FileManager.default.createDirectory(at: home, withIntermediateDirectories: true)

        let configStore = AppConfigStore(configURL: home.appendingPathComponent("config.json"))
        let service = await CompositeUsageService(
            configStore: configStore,
            localLogService: LocalLogUsageService(home: home)
        )

        try? configStore.save(AppConfig())
        let both = await service.snapshots(now: now)
        expect(both.map(\.provider) == [.codex, .claude], "both providers should show by default")
        expect(UsageProvider.allCases == [.codex, .claude, .antigravity], "the app lists Codex, Claude, then Antigravity")

        try? configStore.save(AppConfig(codexProviderEnabled: false))
        let claudeOnly = await service.snapshots(now: now)
        expect(claudeOnly.map(\.provider) == [.claude], "unchecked Codex should be hidden")

        try? configStore.save(AppConfig(claudeProviderEnabled: false))
        let codexOnly = await service.snapshots(now: now)
        expect(codexOnly.map(\.provider) == [.codex], "unchecked Claude should be hidden")
        expect(codexOnly.first?.primaryMetricTitle == "Codex limit" && codexOnly.first?.percentDisplay == "--%",
               "missing Codex quota should show neither a guessed duration nor a percentage")

        try? configStore.save(AppConfig(claudeProviderEnabled: false, codexProviderEnabled: false))
        let none = await service.snapshots(now: now)
        expect(none.isEmpty, "hiding both providers should produce no snapshots")

        try? configStore.save(AppConfig(localLogEnabled: false, codexProviderEnabled: false))
        let disabledClaude = await service.snapshots(now: now)
        expect(
            disabledClaude.map(\.provider) == [.claude],
            "disabled-sync placeholders should also respect provider visibility"
        )
    }

    static func checkClaudePlanResolution() {
        func resolve(
            _ organizationType: String?,
            tiers: [String] = [],
            override: String = "auto"
        ) -> ClaudePlanResolution {
            LocalLogUsageService.resolveClaudePlan(
                organizationType: organizationType,
                rateLimitTiers: tiers,
                override: override
            )
        }

        expect(resolve("claude_pro").key == "claude_pro", "claude_pro org type should resolve to Pro")
        expect(resolve("claude_pro").cap == 2_000_000, "Pro cap should be 2M weighted tokens")

        // Real accounts report organizationType "claude_max" for both Max
        // tiers; 5x vs 20x only shows up in the rate-limit tier strings.
        expect(
            resolve("claude_max", tiers: ["default_claude_max_20x"]).key == "claude_max_20x",
            "Max with 20x rate-limit tier should resolve to Max 20x"
        )
        expect(
            resolve("claude_max", tiers: ["default_claude_max_20x"]).cap == 40_000_000,
            "Max 20x cap should be 40M weighted tokens"
        )
        expect(
            resolve("claude_max", tiers: ["default_claude_max_5x"]).key == "claude_max_5x",
            "Max with 5x rate-limit tier should resolve to Max 5x"
        )
        expect(
            resolve("claude_max", tiers: [String]()).key == "claude_max",
            "Max without tier info should stay generic Max"
        )
        expect(
            resolve("claude_max", tiers: [String]()).cap == 10_000_000,
            "generic Max should default to the 5x cap"
        )
        expect(
            resolve("claude_max_20x").key == "claude_max_20x",
            "legacy claude_max_20x org type should still resolve"
        )
        expect(
            resolve(nil, tiers: ["default_claude_max_20x"]).key == "claude_max_20x",
            "rate-limit tier alone should resolve Max 20x"
        )

        expect(resolve("claude_team").cap == 2_000_000, "Team should start from the Pro cap")
        expect(resolve(nil).key == "estimated", "missing org type should resolve to estimated")
        expect(resolve("").key == "estimated", "empty org type should resolve to estimated")

        expect(
            resolve("claude_pro", override: "max_20x").cap == 40_000_000,
            "manual Max 20x override should win over detection"
        )
        expect(
            resolve("claude_max", tiers: ["default_claude_max_20x"], override: "pro").key == "claude_pro",
            "manual Pro override should win over detection"
        )
        expect(
            resolve("claude_pro", override: "bogus").key == "claude_pro",
            "unknown override value should fall back to auto detection"
        )
    }

    static func checkOfficialUsageParsers(now: Date) {
        let claudeJSON = """
        {
          "five_hour": {"utilization": 33.0, "resets_at": "2026-04-11T07:00:00.528743+00:00"},
          "seven_day": {"utilization": 13.5, "resets_at": "2026-04-17T00:59:59.951713+00:00"},
          "seven_day_opus": null
        }
        """.data(using: .utf8)!
        let claude = CLIOAuthUsageService.parseClaudeOAuthUsage(data: claudeJSON, now: now)

        expect(claude != nil, "Claude OAuth usage JSON should parse")
        expect(claude?.primary.usedPercent == 33.0, "Claude five_hour utilization should parse")
        expect(claude?.primary.resetsAt != nil, "Claude microsecond resets_at should parse")
        expect(claude?.secondary?.usedPercent == 13.5, "Claude seven_day utilization should parse")

        let codexNestedJSON = """
        {
          "plan_type": "plus",
          "rate_limits": {
            "primary": {"used_percent": 23.0, "window_minutes": 300, "resets_in_seconds": 5400},
            "secondary": {"used_percent": 11.0, "window_minutes": 10080, "resets_in_seconds": 320000}
          }
        }
        """.data(using: .utf8)!
        let codexNested = CLIOAuthUsageService.parseCodexWhamUsage(data: codexNestedJSON, now: now)

        expect(codexNested != nil, "Codex nested rate_limits JSON should parse")
        expect(codexNested?.primary.usedPercent == 23.0, "Codex primary used_percent should parse")
        expect(codexNested?.primary.resetsAt == now.addingTimeInterval(5400), "Codex resets_in_seconds should be relative")
        expect(codexNested?.secondary?.usedPercent == 11.0, "Codex secondary used_percent should parse")
        expect(codexNested?.planLabel == "plus", "Codex plan_type should parse")

        let codexWindowJSON = """
        {
          "rate_limit": {
            "secondary_window": {"used_percent": 40, "limit_window_seconds": 604800, "reset_time_ms": 1800600000000},
            "primary_window": {"used_percent": 80, "limit_window_seconds": 18000, "reset_time_ms": 1800010000000}
          }
        }
        """.data(using: .utf8)!
        let codexWindows = CLIOAuthUsageService.parseCodexWhamUsage(data: codexWindowJSON, now: now)

        expect(codexWindows != nil, "Codex window-style JSON should parse")
        expect(codexWindows?.primary.usedPercent == 80, "shorter window should stay primary")
        expect(codexWindows?.primary.windowMinutes == 300, "limit_window_seconds should convert to minutes")
        expect(
            codexWindows?.primary.resetsAt == Date(timeIntervalSince1970: 1_800_010_000),
            "reset_time_ms should parse as absolute milliseconds"
        )
        expect(codexWindows?.secondary?.usedPercent == 40, "longer window should become secondary")
    }

    static func checkWeeklySnapshot(now: Date) {
        let claudeJSON = """
        {
          "five_hour": {"utilization": 40.0, "resets_at": "2026-04-11T07:00:00Z"},
          "seven_day": {"utilization": 90.0, "resets_at": "2026-04-17T00:00:00Z"}
        }
        """.data(using: .utf8)!

        guard let claudeReading = CLIOAuthUsageService.parseClaudeOAuthUsage(data: claudeJSON, now: now) else {
            expect(false, "Claude weekly fixture should parse")
            return
        }

        let claude = CLIOAuthUsageService.makeSnapshot(
            provider: .claude,
            reading: claudeReading,
            now: now,
            source: "fixture",
            detail: "fixture"
        )

        expectClose(claude.percent, 60, "Claude 5h left should be 60")
        expectClose(claude.weekly?.percentLeft, 10, "Claude weekly left should be 10")
        expect(claude.status == .critical, "Claude weekly 10% left should drive status")
        expect(claude.secondaryValue?.contains("7 day") != true, "Claude secondaryValue should not contain 7 day")

        let codexJSON = """
        {
          "rate_limits": {
            "primary": {"used_percent": 40.0, "window_minutes": 300, "resets_in_seconds": 3600},
            "secondary": {"used_percent": 90.0, "window_minutes": 10080, "resets_in_seconds": 360000}
          }
        }
        """.data(using: .utf8)!

        guard let codexReading = CLIOAuthUsageService.parseCodexWhamUsage(data: codexJSON, now: now) else {
            expect(false, "Codex weekly fixture should parse")
            return
        }

        let codex = CLIOAuthUsageService.makeSnapshot(
            provider: .codex,
            reading: codexReading,
            now: now,
            source: "fixture",
            detail: "fixture"
        )

        expectClose(codex.percent, 60, "Codex 5h left should be 60")
        expectClose(codex.weekly?.percentLeft, 10, "Codex weekly left should be 10")
        expect(codex.status == .critical, "Codex weekly 10% left should drive status")
        expect(codex.secondaryValue?.contains("7 day") != true, "Codex secondaryValue should not contain 7 day")
    }

    static func checkMenuBarEntries(now: Date) {
        let snapshots = [
            UsageSnapshot(
                provider: .claude,
                status: .ok,
                used: 62,
                limit: nil,
                percent: 62,
                resetAt: nil,
                updatedAt: now,
                message: nil,
                unit: "%",
                weekly: UsageWindow(percentLeft: 40, resetAt: nil)
            ),
            UsageSnapshot(
                provider: .codex,
                status: .ok,
                used: 41,
                limit: nil,
                percent: 41,
                resetAt: nil,
                updatedAt: now,
                message: nil,
                unit: "%"
            )
        ]

        let entries = UsageStore.menuBarEntries(snapshots: snapshots)

        expect(entries.count == 2, "menu bar entries should include Claude and Codex")
        expect(entries.map(\.mark) == ["X", "C"], "the menu bar should list Codex, then Claude")
        expectClose(entries.first?.percentLeft, 41, "Codex menu bar percent should use the primary value")
        expectClose(entries.last?.percentLeft, 40, "Claude menu bar percent should use the constrained weekly value")
        expect(entries.map(\.text) == ["X41", "C40"], "official values should show without a mark")
        expect(MenuBarEntry(mark: "X", percentLeft: 41, status: .ok, isLocal: true).text == "X~41",
               "a local value should be marked in the menu bar")
        expect(MenuBarEntry(mark: "A", percentLeft: nil, status: .unknown).text == "A--",
               "a missing value should show dashes")
    }

    static func checkOnboardingDetection() {
        let home = FileManager.default.temporaryDirectory
            .appendingPathComponent("UsageKunCoreCheck-\(UUID().uuidString)", isDirectory: true)
        defer {
            try? FileManager.default.removeItem(at: home)
        }

        do {
            let codexDirectory = home.appendingPathComponent(".codex", isDirectory: true)
            try FileManager.default.createDirectory(at: codexDirectory, withIntermediateDirectories: true)
            try "{}".write(to: codexDirectory.appendingPathComponent("auth.json"), atomically: true, encoding: .utf8)
        } catch {
            expect(false, "test Codex sign-in fixture should be writable: \(error)")
        }

        var detection = OnboardingDetector.detect(home: home)
        expect(detection.codexSignInFound == true, "Codex auth.json should be detected")
        expect(detection.claudeSignInFound == false, "Claude sign-in should not be detected yet")

        do {
            try "{}".write(to: home.appendingPathComponent(".claude.json"), atomically: true, encoding: .utf8)
        } catch {
            expect(false, "test Claude sign-in fixture should be writable: \(error)")
        }

        detection = OnboardingDetector.detect(home: home)
        expect(detection.codexSignInFound == true, "Codex detection should remain true")
        expect(detection.claudeSignInFound == true, "Claude .claude.json should be detected")
        expect(detection.anyFound == true, "detection should report anyFound")
    }

    static func checkNotificationPlanner(now: Date) {
        func snapshot(percent: Double, resetAt: Date?, updatedAt: Date, localLabel: String? = nil) -> UsageSnapshot {
            UsageSnapshot(
                provider: .claude,
                status: UsageStatusRules.status(primaryLeft: percent, weeklyLeft: nil),
                used: percent,
                limit: nil,
                percent: percent,
                resetAt: resetAt,
                updatedAt: updatedAt,
                message: nil,
                unit: "%",
                localLabel: localLabel
            )
        }

        let resetAt = now.addingTimeInterval(3600)
        let previous30 = snapshot(percent: 30, resetAt: resetAt, updatedAt: now)
        let current24 = snapshot(percent: 24, resetAt: resetAt, updatedAt: now.addingTimeInterval(60))

        var plan = UsageNotificationPlanner.plan(
            previous: [previous30],
            current: [current24],
            alreadyNotified: []
        )
        expect(plan.events.count == 1, "crossing 25% should create one notification")
        expect(plan.events.first?.dedupKey == "claude.5h.threshold25", "25% notification key should be stable")
        expect(plan.notified.contains("claude.5h.threshold25"), "25% key should be marked notified")
        expect(plan.events.first?.body.hasPrefix("24% left (resets ") == true, "an official warning needs no mark")

        let estimate24 = snapshot(percent: 24, resetAt: resetAt, updatedAt: now.addingTimeInterval(60), localLabel: "Local estimate")
        let estimatePlan = UsageNotificationPlanner.plan(previous: [previous30], current: [estimate24], alreadyNotified: [])
        expect(estimatePlan.events.first?.body.hasPrefix("24% left (local estimate) (resets ") == true,
               "a warning from a local estimate must say so")

        plan = UsageNotificationPlanner.plan(
            previous: [previous30],
            current: [current24],
            alreadyNotified: plan.notified
        )
        expect(plan.events.isEmpty, "already notified 25% crossing should not repeat")

        let current9 = snapshot(percent: 9, resetAt: resetAt, updatedAt: now.addingTimeInterval(120))
        plan = UsageNotificationPlanner.plan(
            previous: [current24],
            current: [current9],
            alreadyNotified: plan.notified
        )
        expect(plan.events.count == 1, "crossing 10% should create one notification")
        expect(plan.events.first?.dedupKey == "claude.5h.threshold10", "10% notification key should be stable")

        let resetPrevious = snapshot(
            percent: 9,
            resetAt: now.addingTimeInterval(-10),
            updatedAt: now.addingTimeInterval(-20)
        )
        let resetCurrent = snapshot(
            percent: 95,
            resetAt: now.addingTimeInterval(5 * 60 * 60),
            updatedAt: now
        )
        plan = UsageNotificationPlanner.plan(
            previous: [resetPrevious],
            current: [resetCurrent],
            alreadyNotified: plan.notified
        )
        expect(plan.events.count == 1, "reset recovery should create one notification")
        expect(plan.events.first?.dedupKey.contains(".reset.") == true, "reset notification should use a reset key")
        expect(plan.events.first?.body == "95% left.", "an official reset notice needs no mark")
        let estimate95 = snapshot(percent: 95, resetAt: resetCurrent.resetAt, updatedAt: now, localLabel: "Local estimate")
        let estimateReset = UsageNotificationPlanner.plan(previous: [resetPrevious], current: [estimate95], alreadyNotified: [])
        expect(estimateReset.events.first?.body == "95% left (local estimate).",
               "a reset notice from a local estimate must say so")
        expect(!plan.notified.contains("claude.5h.threshold25"), "reset should clear threshold25 key")
        expect(!plan.notified.contains("claude.5h.threshold10"), "reset should clear threshold10 key")
    }

    @MainActor
    static func checkClaudeDedup(now: Date) async {
        let home = FileManager.default.temporaryDirectory
            .appendingPathComponent("UsageKunCoreCheck-\(UUID().uuidString)", isDirectory: true)
        defer {
            try? FileManager.default.removeItem(at: home)
        }

        do {
            try writeClaudeFixture(home: home, now: now)
        } catch {
            expect(false, "test Claude fixture should be writable: \(error)")
        }

        let snapshots = await LocalLogUsageService(home: home).snapshots(now: now)
        guard let claude = snapshots.first(where: { $0.provider == .claude }) else {
            expect(false, "local log service should return Claude snapshot")
            return
        }

        let expectedPercent = 100 - 5_500.0 / 2_000_000.0 * 100
        expectClose(claude.percent, expectedPercent, "Claude dedup should use 5.5K weighted tokens")
        expect(claude.message?.contains("5.5K weighted tok") == true, "Claude message should show deduplicated weighted usage")
        expect(claude.message?.contains("8.5K") != true, "Claude message should not show naive duplicate total")
    }

    @MainActor
    static func checkClaudeCalibration(now: Date) async {
        let home = FileManager.default.temporaryDirectory
            .appendingPathComponent("UsageKunCoreCheck-\(UUID().uuidString)", isDirectory: true)
        let calibrationURL = home.appendingPathComponent("claude_calibration.json")
        let calibrationStore = ClaudeCalibrationStore(fileURL: calibrationURL)
        defer {
            try? FileManager.default.removeItem(at: home)
        }

        do {
            try writeClaudeFixture(home: home, now: now, scale: 100)
        } catch {
            expect(false, "test Claude calibration fixture should be writable: \(error)")
        }

        let service = LocalLogUsageService(home: home, calibrationStore: calibrationStore)
        _ = await service.snapshots(now: now)
        // This official window opened half an hour before the fixture's first row.
        service.recordClaudeOfficialSample(usedPercent: 25, resetAt: now.addingTimeInterval(4 * 3600), now: now)

        let calibration = calibrationStore.load()
        expect(calibration != nil, "Claude calibration should be saved")
        expectClose(calibration?.capEstimate, 2_200_000, "Claude calibration cap should be learned from official used percent")
        expect(calibration?.sampleCount == 1, "Claude calibration should record sample count")

        let snapshots = await service.snapshots(now: now)
        guard let claude = snapshots.first(where: { $0.provider == .claude }) else {
            expect(false, "calibrated local log service should return Claude snapshot")
            return
        }

        expect(claude.message?.contains("(calibrated)") == true, "Claude message should mark calibrated cap")
        expectClose(claude.percent, 75, "Claude calibrated percent should use learned cap")
    }

    static func checkClaudePricing() {
        let opusCost = LocalLogUsageService.claudeCostEstimateUSD(
            model: "claude-opus-4-8",
            input: 1_000_000,
            output: 1_000_000,
            cacheWrite: 0,
            cacheWrite5m: 0,
            cacheWrite1h: 0,
            cacheRead: 0
        )
        expectClose(opusCost, 30, "opus-4-8 should cost $5 in + $25 out per 1M tokens")

        let fableCost = LocalLogUsageService.claudeCostEstimateUSD(
            model: "claude-fable-5",
            input: 1_000_000,
            output: 1_000_000,
            cacheWrite: 0,
            cacheWrite5m: 0,
            cacheWrite1h: 0,
            cacheRead: 0
        )
        expectClose(fableCost, 60, "fable-5 should cost $10 in + $50 out per 1M tokens")

        let cacheCost = LocalLogUsageService.claudeCostEstimateUSD(
            model: "claude-opus-4-8",
            input: 0,
            output: 0,
            cacheWrite: 1_000_000,
            cacheWrite5m: 400_000,
            cacheWrite1h: 600_000,
            cacheRead: 0
        )
        expectClose(cacheCost, 0.4 * 6.25 + 0.6 * 10, "cache write must not be double counted")
    }

    static func writeClaudeFixture(home: URL, now: Date, scale: Double = 1) throws {
        let project = home.appendingPathComponent(".claude/projects/p", isDirectory: true)
        let logFile = project.appendingPathComponent("session.jsonl")
        try FileManager.default.createDirectory(at: project, withIntermediateDirectories: true)

        let t1 = isoString(now.addingTimeInterval(-30 * 60))
        let t2 = isoString(now.addingTimeInterval(-20 * 60))
        let firstInput = Int(1_000 * scale)
        let firstOutput = Int(500 * scale)
        let secondInput = Int(2_000 * scale)
        let secondOutput = Int(1_000 * scale)
        let secondCacheRead = Int(10_000 * scale)
        let content = """
        {"type":"assistant","timestamp":"\(t1)","sessionId":"s1","requestId":"req_1","message":{"id":"msg_1","model":"claude-opus-4-8","usage":{"input_tokens":\(firstInput),"output_tokens":\(firstOutput),"cache_creation_input_tokens":0,"cache_read_input_tokens":0}}}
        {"type":"assistant","timestamp":"\(t1)","sessionId":"s1","requestId":"req_1","message":{"id":"msg_1","model":"claude-opus-4-8","usage":{"input_tokens":\(firstInput),"output_tokens":\(firstOutput),"cache_creation_input_tokens":0,"cache_read_input_tokens":0}}}
        {"type":"assistant","timestamp":"\(t1)","sessionId":"s1","requestId":"req_1","message":{"id":"msg_1","model":"claude-opus-4-8","usage":{"input_tokens":\(firstInput),"output_tokens":\(firstOutput),"cache_creation_input_tokens":0,"cache_read_input_tokens":0}}}
        {"type":"assistant","timestamp":"\(t2)","sessionId":"s1","requestId":"req_2","message":{"id":"msg_2","model":"claude-opus-4-8","usage":{"input_tokens":\(secondInput),"output_tokens":\(secondOutput),"cache_creation_input_tokens":0,"cache_read_input_tokens":\(secondCacheRead)}}}
        """
        try content.write(to: logFile, atomically: true, encoding: .utf8)
    }

    static func isoString(_ date: Date) -> String {
        let formatter = ISO8601DateFormatter()
        formatter.formatOptions = [.withInternetDateTime]
        return formatter.string(from: date)
    }

    static func expectClose(_ actual: Double?, _ expected: Double, _ message: String) {
        guard let actual else {
            expect(false, message)
            return
        }

        expect(abs(actual - expected) < 0.0001, message)
    }

    @MainActor
    static func runLiveOfficialUsageCheck(now: Date) async {
        let service = CLIOAuthUsageService()

        print("-- live: Claude official usage --")
        switch await service.claudeSnapshot(now: now) {
        case .success(let snapshot):
            print("percent left: \(snapshot.percentDisplay)")
            print("reset: \(snapshot.resetAt.map { $0.description } ?? "--")")
            print("secondary: \(snapshot.secondaryValue ?? "--")")
            print("message: \(snapshot.message ?? "--")")
        case .failure(let failure):
            print("failed: \(failure.reason)")
        }

        print("-- live: Codex official usage --")
        switch await service.codexSnapshot(now: now) {
        case .success(let snapshot):
            print("percent left: \(snapshot.percentDisplay)")
            print("reset: \(snapshot.resetAt.map { $0.description } ?? "--")")
            print("secondary: \(snapshot.secondaryValue ?? "--")")
            print("message: \(snapshot.message ?? "--")")
        case .failure(let failure):
            print("failed: \(failure.reason)")
        }
    }

    @MainActor
    static func runClaudeEstimate(now: Date) async {
        let snapshots = await LocalLogUsageService().snapshots(now: now)
        let claude = snapshots.first { $0.provider == .claude }

        print("-- claude-estimate: local Claude --")
        print("percent left: \(claude?.percentDisplay ?? "--")")
        print("reset: \(claude?.resetAt.map { $0.description } ?? "--")")
        print("message: \(claude?.message ?? "--")")
    }

    @MainActor
    static func runLiveCodexCompositeCheck(now: Date) async {
        let configURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("usage-kun-live-codex-\(UUID().uuidString).json")
        let configStore = AppConfigStore(configURL: configURL)
        defer {
            try? FileManager.default.removeItem(at: configURL)
        }

        do {
            try configStore.save(AppConfig(
                localLogEnabled: true,
                claudeOfficialUsageEnabled: false,
                codexOfficialUsageEnabled: true
            ))
        } catch {
            expect(false, "live Codex config should be writable: \(error)")
        }

        let service = CompositeUsageService(
            configStore: configStore
        )
        let snapshots = await service.snapshots(now: now)
        let codex = snapshots.first { $0.provider == .codex }

        print("-- live: Composite Codex --")
        print("Codex: \(codex?.percentDisplay ?? "--") source=\(codex?.source ?? "--")")

        expect(codex != nil, "composite service should return Codex")
    }
}

extension UsageKunCoreCheck {
    static func checkAntigravityConfiguration() {
        expect(!AppConfig().antigravityProviderEnabled, "Antigravity should be opt-in")
        let oldConfig = try! JSONDecoder().decode(AppConfig.self, from: Data("""
        {"claudeProviderEnabled":false,"codexProviderEnabled":true,"codexOfficialUsageEnabled":true,
         "refreshIntervalMinutes":10,"onboardingCompleted":true}
        """.utf8))
        expect(!oldConfig.antigravityProviderEnabled, "old config must not silently enable Antigravity")
        expect(!oldConfig.claudeProviderEnabled && oldConfig.codexProviderEnabled,
               "adding Antigravity must preserve the existing Codex-only selection")
        expect(oldConfig.codexOfficialUsageEnabled && oldConfig.refreshIntervalMinutes == 10,
               "old sync and refresh preferences must survive migration")
        expect(oldConfig.onboardingCompleted, "adding a provider must preserve completed onboarding")
        for enabled in [false, true] {
            var config = oldConfig
            config.antigravityProviderEnabled = enabled
            let decoded = try! JSONDecoder().decode(AppConfig.self, from: JSONEncoder().encode(config))
            expect(decoded == config, "Antigravity selection and all existing config should round-trip")
        }
    }

    static func antigravitySummary(_ buckets: String, now: Date) -> UsageSnapshot? {
        AntigravityUsageService.parseSummary(data: Data("""
        {"response":{"groups":[{"displayName":"Gemini Models","buckets":[\(buckets)]}]}}
        """.utf8), now: now)
    }

    static func checkAntigravityQuotas(now: Date) {
        let snapshot = antigravitySummary("""
        {"bucketId":"gemini-weekly","window":"weekly","remainingFraction":1,"resetTime":"2026-09-09T13:00:00Z"},
        {"bucketId":"gemini-5h","window":"5h","remainingFraction":0.375,"resetTime":"2026-09-09T12:00:00.125Z"}
        """, now: now)!
        expect(snapshot.provider == .antigravity && snapshot.updatedAt == now,
               "Antigravity summary should identify its provider and supplied refresh time")
        expectClose(snapshot.percent, 37.5, "remaining fraction should convert to primary percent left")
        expectClose(snapshot.weekly?.percentLeft, 100, "explicit full weekly quota should remain 100%")
        expect(snapshot.status == .ok, "both available windows above warning should be ready")
        let expectedReset = ISO8601DateFormatter().date(from: "2026-09-09T12:00:00Z")!.addingTimeInterval(0.125)
        expect(snapshot.resetAt != nil, "fractional ISO reset timestamps should parse")
        expect(abs(snapshot.resetAt!.timeIntervalSince(expectedReset)) < 0.001,
               "fractional ISO reset timestamps must preserve their time")
        expect(snapshot.weekly?.resetAt == ISO8601DateFormatter().date(from: "2026-09-09T13:00:00Z"),
               "whole-second ISO reset timestamps should parse")

        let observedShape = antigravitySummary("""
        {"bucketId":"gemini-5h","window":"5h","remainingFraction":0},
        {"bucketId":"gemini-weekly","window":"weekly","remainingFraction":0.64844364}
        """, now: now)!
        expectClose(observedShape.percent, 0, "an explicit zero is a known exhausted quota")
        expectClose(observedShape.weekly?.percentLeft, 64.844364, "fractional weekly quota must retain precision")
        expect(observedShape.status == .critical, "an explicit exhausted quota should be critical")
        let full = antigravitySummary("""
        {"bucketId":"gemini-5h","remainingFraction":1,"disabled":false},
        {"bucketId":"gemini-weekly","remainingFraction":1}
        """, now: now)!
        expectClose(full.percent, 100, "a full primary quota must remain 100%")
        expect(full.status == .ok, "full windows should be ready when optional window labels are absent")
        let disabled = antigravitySummary("""
        {"bucketId":"gemini-5h","remainingFraction":0.5,"disabled":true},
        {"bucketId":"gemini-weekly","remainingFraction":1}
        """, now: now)!
        expect(disabled.percent == nil && disabled.status == .unknown,
               "disabled bucket must stay unknown like Antigravity's quota component")

        let invalidFields = [
            "", // Missing is distinct from an explicit zero.
            ",\"remainingFraction\":null", ",\"remainingFraction\":-0.01",
            ",\"remainingFraction\":1.01", ",\"remainingFraction\":true",
            ",\"remainingFraction\":false", ",\"remainingFraction\":\"0.5\"",
            ",\"remainingFraction\":[]", ",\"remainingFraction\":{}",
            ",\"remainingAmount\":50", ",\"remainingFraction\":0.5,\"remainingAmount\":50",
            ",\"remainingFraction\":0.5,\"disabled\":\"false\"",
            ",\"remainingFraction\":0.5,\"disabled\":0",
            ",\"remainingFraction\":0.5,\"window\":\"weekly\""
        ]
        for fields in invalidFields {
            let unknown = antigravitySummary("""
            {"bucketId":"gemini-5h"\(fields)},
            {"bucketId":"gemini-weekly","remainingFraction":1}
            """, now: now)!
            expect(unknown.percent == nil && unknown.used == nil && unknown.status == .unknown,
                   "missing or invalid primary quota must stay unknown: \(fields)")
            expectClose(unknown.weekly?.percentLeft, 100, "invalid primary quota must not discard known weekly quota")
        }
        let noPrimary = antigravitySummary("{\"bucketId\":\"gemini-weekly\",\"remainingFraction\":0.5}", now: now)!
        expect(noPrimary.percent == nil && noPrimary.status == .unknown,
               "a missing primary window should leave the overall state unknown")
        expectClose(noPrimary.weekly?.percentLeft, 50, "known weekly quota should survive missing primary quota")
        let noWeekly = antigravitySummary("{\"bucketId\":\"gemini-5h\",\"remainingFraction\":0.5}", now: now)!
        expectClose(noWeekly.percent, 50, "known primary quota should survive missing weekly quota")
        expect(noWeekly.weekly?.percentLeft == nil && noWeekly.status == .unknown,
               "missing weekly quota must not imply full weekly availability")
        let partialExhausted = antigravitySummary("{\"bucketId\":\"gemini-weekly\",\"remainingFraction\":0}", now: now)!
        expect(partialExhausted.percent == nil && partialExhausted.status == .critical,
               "a known exhausted weekly window should remain critical when primary is unknown")
        let duplicate = antigravitySummary("""
        {"bucketId":"gemini-5h","remainingFraction":0.2},
        {"bucketId":"gemini-5h","remainingFraction":0.8},
        {"bucketId":"gemini-weekly","remainingFraction":1}
        """, now: now)!
        expect(duplicate.percent == nil && duplicate.status == .unknown,
               "conflicting duplicate buckets must not arbitrarily select a quota")
        let invalidReset = antigravitySummary("""
        {"bucketId":"gemini-5h","remainingFraction":0.2,"resetTime":"not-a-date"},
        {"bucketId":"gemini-weekly","remainingFraction":1}
        """, now: now)!
        expect(invalidReset.resetAt == nil, "invalid reset dates must not be fabricated")
        expectClose(invalidReset.percent, 20, "an invalid reset must not discard a valid quota")
        for malformed in ["", "{", "[]", "null", "{}", "{\"response\":{\"groups\":{}}}",
                          "{\"userStatus\":{\"cascadeModelConfigData\":{\"clientModelConfigs\":[]}}}"] {
            expect(AntigravityUsageService.parseSummary(data: Data(malformed.utf8), now: now) == nil,
                   "malformed or obsolete model data should fail safely")
        }
        let nonGeminiJSON = """
        {"response":{"groups":[{"displayName":"Claude Models","buckets":[
          {"bucketId":"gemini-5h","remainingFraction":1},{"bucketId":"gemini-weekly","remainingFraction":1}
        ]}]}}
        """
        expect(AntigravityUsageService.parseSummary(data: Data(nonGeminiJSON.utf8), now: now) == nil,
               "non-Gemini groups must not substitute another provider's quota")
        let empty = antigravitySummary("", now: now)!
        expect(empty.percent == nil && empty.weekly?.percentLeft == nil && empty.status == .unknown,
               "empty bucket lists must produce unknown usage")
    }

    @MainActor
    static func checkAntigravityProviderVisibility(now: Date) async {
        let home = FileManager.default.temporaryDirectory.appendingPathComponent("UsageKunCoreCheck-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: home) }
        let configStore = AppConfigStore(configURL: home.appendingPathComponent("config.json"))
        let fixture = antigravitySummary("""
        {"bucketId":"gemini-5h","remainingFraction":0.4},{"bucketId":"gemini-weekly","remainingFraction":0.8}
        """, now: now)!
        var fetchCount = 0
        let service = CompositeUsageService(configStore: configStore,
                                            localLogService: LocalLogUsageService(home: home),
                                            antigravitySnapshot: { date in
            expect(date == now, "composite should forward the refresh time to Antigravity")
            fetchCount += 1
            return fixture
        })
        var config = AppConfig(localLogEnabled: false, claudeProviderEnabled: false, codexProviderEnabled: false)
        try! configStore.save(config)
        let disabled = await service.snapshots(now: now)
        expect(disabled.isEmpty && fetchCount == 0, "disabled Antigravity must neither fetch nor display")
        config.antigravityProviderEnabled = true
        try! configStore.save(config)
        let enabled = await service.snapshots(now: now)
        expect(enabled == [fixture] && fetchCount == 1,
               "Antigravity should work with all existing providers and sync sources disabled")
        config.codexProviderEnabled = true
        try! configStore.save(config)
        let codexAndGemini = await service.snapshots(now: now)
        expect(codexAndGemini.map(\.provider) == [.codex, .antigravity] && fetchCount == 2,
               "Antigravity should coexist with a disabled-sync Codex placeholder")
        config.antigravityProviderEnabled = false
        try! configStore.save(config)
        let codexOnly = await service.snapshots(now: now)
        expect(codexOnly.map(\.provider) == [.codex] && fetchCount == 2,
               "disabling Antigravity must stop fetching and preserve Codex selection")

        // Codex and Claude can use different sources, so one may have data while the other has none.
        let offline = CompositeUsageService(
            configStore: configStore,
            localLogService: LocalLogUsageService(home: home),
            cliOAuthService: CLIOAuthUsageService(
                home: home,
                session: OfflineProvider.session(),
                keychainWait: .seconds(5),
                readKeychain: { _ in .missing }
            ),
            antigravitySnapshot: { _ in fixture }
        )
        for sources in 0..<8 {
            for selection in 0..<8 {
                let shown = UsageProvider.allCases.enumerated().filter { selection & (1 << $0.offset) != 0 }.map(\.element)
                try! configStore.save(AppConfig(localLogEnabled: sources & 1 != 0,
                                                claudeOfficialUsageEnabled: sources & 2 != 0,
                                                codexOfficialUsageEnabled: sources & 4 != 0,
                                                claudeProviderEnabled: shown.contains(.claude),
                                                codexProviderEnabled: shown.contains(.codex),
                                                antigravityProviderEnabled: shown.contains(.antigravity)))
                let snapshots = await offline.snapshots(now: now)
                expect(snapshots.map(\.provider) == shown, "every selection and source should keep the app's order")
                expect(UsageStore.menuBarEntries(snapshots: snapshots.reversed()).map(\.mark) == shown.map(\.mark),
                       "the menu bar should keep the app's order for every selection")
            }
        }
    }

    @MainActor
    static func checkProviderToggleDuringRefresh(now: Date) async {
        let home = FileManager.default.temporaryDirectory.appendingPathComponent("UsageKunCoreCheck-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: home) }
        let configStore = AppConfigStore(configURL: home.appendingPathComponent("config.json"))
        var config = AppConfig(localLogEnabled: false, claudeProviderEnabled: false,
                               codexProviderEnabled: true, antigravityProviderEnabled: true)
        try! configStore.save(config)
        let service = ControlledUsageService()
        let store = UsageStore(service: service, configStore: configStore)
        var publishedProviders: [[UsageProvider]] = []
        let observer = store.$snapshots.sink { publishedProviders.append($0.map(\.provider)) }
        defer { observer.cancel() }

        await withCheckedContinuation { firstRequested in
            service.onRequest = { count in
                if count == 1 { firstRequested.resume() }
            }
            store.refresh()
        }
        config.antigravityProviderEnabled = false
        store.updateConfig(config)
        expect(service.callCount == 1, "a toggle should queue a refresh while the current request is pending")
        let stale = antigravitySummary("""
        {"bucketId":"gemini-5h","remainingFraction":0.5},{"bucketId":"gemini-weekly","remainingFraction":0.8}
        """, now: now)!
        await withCheckedContinuation { secondRequested in
            service.onRequest = { count in
                if count == 2 { secondRequested.resume() }
            }
            service.pending.removeFirst().resume(returning: [stale])
        }
        expect(service.callCount == 2, "a provider toggle must trigger a second refresh without waiting for the timer")
        expect(!publishedProviders.contains(where: { $0.contains(.antigravity) }),
               "the result from before the toggle must never publish the disabled provider")
        let codex = UsageSnapshot(provider: .codex, status: .ok, used: 70, limit: nil,
                                  percent: 70, resetAt: nil, updatedAt: now, message: nil)
        var finishedObserver: AnyCancellable?
        await withCheckedContinuation { finished in
            finishedObserver = store.$isRefreshing.sink { refreshing in
                if !refreshing { finished.resume() }
            }
            service.pending.removeFirst().resume(returning: [codex])
        }
        finishedObserver?.cancel()
        expect(store.snapshots == [codex] && !store.isRefreshing,
               "the queued refresh should publish only the newly selected providers")
        expect(service.callCount == 2, "one in-flight toggle should not create extra refreshes")
    }

    static func checkAntigravityMenuIsolation(now: Date) {
        let codex = UsageSnapshot(provider: .codex, status: .ok, used: 65, limit: nil,
                                  percent: 65, resetAt: nil, updatedAt: now, message: nil,
                                  weekly: UsageWindow(percentLeft: 45, resetAt: nil))
        let claude = UsageSnapshot(provider: .claude, status: .warning, used: 30, limit: nil,
                                   percent: 30, resetAt: nil, updatedAt: now, message: nil)
        let gemini = antigravitySummary("""
        {"bucketId":"gemini-5h","remainingFraction":0.7},{"bucketId":"gemini-weekly","remainingFraction":0.1}
        """, now: now)!
        let before = UsageStore.menuBarEntries(snapshots: [codex, claude])
        let after = UsageStore.menuBarEntries(snapshots: [gemini, codex, claude])
        expect(Array(after.prefix(2)) == before, "adding Gemini must not change Claude or Codex menu entries")
        expect(after.map(\.mark) == ["X", "C", "A"], "the menu bar should list Codex, Claude, then Antigravity")
        expectClose(after.last?.percentLeft, 10, "Gemini menu should use its constrained weekly quota")
        expect(after.last?.status == .critical, "Gemini menu entry should retain its quota status")
        expect(UsageStore.menuBarEntries(snapshots: [codex]).map(\.mark) == ["X"],
               "Codex-only snapshots must keep a Codex-only menu")
        for buckets in ["", "{\"bucketId\":\"gemini-5h\",\"remainingFraction\":0.5}",
                        "{\"bucketId\":\"gemini-weekly\",\"remainingFraction\":0.5}"] {
            let entries = UsageStore.menuBarEntries(snapshots: [antigravitySummary(buckets, now: now)!, codex])
            expect(entries.last?.percentLeft == nil && entries.last?.status == .unknown,
                   "an incomplete Gemini quota must remain unknown in the menu")
            expectClose(entries.first?.percentLeft, 45, "unknown Gemini quota must not affect Codex's weekly value")
        }
    }

    static func checkAntigravityNotifications(now: Date) {
        let previous = antigravitySummary("""
        {"bucketId":"gemini-5h","remainingFraction":0.5},{"bucketId":"gemini-weekly","remainingFraction":0.8}
        """, now: now)!
        let current = antigravitySummary("""
        {"bucketId":"gemini-5h","remainingFraction":0.5},{"bucketId":"gemini-weekly","remainingFraction":0.2}
        """, now: now.addingTimeInterval(60))!
        let plan = UsageNotificationPlanner.plan(previous: [previous], current: [current], alreadyNotified: [])
        expect(plan.events.count == 1, "a weekly Gemini threshold crossing should notify once")
        expect(plan.events.first?.dedupKey == "antigravity.weekly.threshold25",
               "Gemini weekly notifications must be isolated from other providers and primary quota")
        expect(plan.events.first?.title.contains("7 day") == true,
               "a weekly Gemini warning should name its actual quota window")
    }

    @MainActor
    static func runLiveAntigravityCheck(now: Date) async {
        let snapshot = await AntigravityUsageService().snapshot(now: now)
        print("-- live: Antigravity Gemini quota --")
        print("status: \(snapshot.status.rawValue)")
        print("5 hour left: \(snapshot.percentDisplay)")
        print("5 hour reset: \(snapshot.resetAt.map { $0.description } ?? "--")")
        print("weekly left: \(snapshot.weekly?.percentLeft.map { String(format: "%.2f%%", $0) } ?? "--")")
        print("weekly reset: \(snapshot.weekly?.resetAt.map { $0.description } ?? "--")")
        print("source: \(snapshot.source)")
        expect(snapshot.provider == .antigravity, "live snapshot should identify Antigravity")
        expect(snapshot.percent != nil && snapshot.weekly?.percentLeft != nil,
               "live Antigravity check requires actual primary and weekly quota values")
    }
}

// MARK: - Antigravity IDE discovery

extension UsageKunCoreCheck {
    static func checkAntigravityNaming() {
        expect(UsageProvider.antigravity.displayName == "Antigravity", "the provider should be shown as Antigravity")
        expect(UsageProvider.antigravity.mark == "A", "the compact menu should mark Antigravity as A")
    }

    private static func connections(
        path: String = "/Users/me/.gemini/bin/agy",
        parent: String = "/Applications/Antigravity IDE.app/Contents/Frameworks/Antigravity IDE Helper (Plugin).app/Contents/MacOS/Antigravity IDE Helper (Plugin)",
        arguments: [String] = ["--hub", "--hub-port=50001", "--app_data_dir=antigravity"],
        token: String? = "fixture-token",
        ports: Set<Int> = [50001]
    ) -> [AntigravityConnection] {
        AntigravityConnection.connections(executablePath: path, parentPath: parent, arguments: [path] + arguments,
                                          environmentToken: token, listeningPorts: ports)
    }

    static func checkAntigravityConnectionRules() {
        // IDE 2.10.0: the token moved from the arguments to the environment.
        let current = connections()
        expect(current.map(\.port) == [50001] && current.first?.csrfToken == "fixture-token",
               "the IDE's agy hub should be found through its environment token")
        let argumentToken = connections(arguments: ["--hub", "--hub-port=50001", "--csrf_token=older-token"], token: nil)
        expect(argumentToken.first?.csrfToken == "older-token", "hubs before 1.5.2 pass the token as an argument")
        expect(connections(path: "/Users/me/.gemini/bin/agy.old").count == 1,
               "a hub renamed by an update while running should still be found")
        expect(connections(ports: [50001, 50002]).map(\.port) == [50001], "only the announced hub port should be used")

        expect(connections(ports: [50002]).isEmpty, "a port the hub does not listen on must never receive the token")
        expect(connections(token: nil).isEmpty, "a hub without a token should be skipped")
        expect(connections(token: "bad\r\nInjected: header").isEmpty, "a malformed token must not reach a request header")
        expect(connections(arguments: ["--hub-port=50001"]).isEmpty, "an interactive agy session is not the IDE hub")
        expect(connections(path: "/Applications/Gemini.app/Contents/Helpers/agy").isEmpty,
               "another app's agy must not be read as the IDE")
        expect(connections(parent: "/Applications/Visual Studio Code.app/Contents/MacOS/Electron").isEmpty,
               "a hub started by another editor must not be read as the IDE")

        // Older versions keep working.
        let legacy = "/Applications/Antigravity.app/Contents/Resources/app/extensions/antigravity/bin/language_server_macos_arm"
        for arguments in [["--csrf_token", "legacy-token"], ["--csrf_token=legacy-token"]] {
            let found = connections(path: legacy, arguments: arguments, token: nil, ports: [50004, 50003])
            expect(found.map(\.port) == [50003, 50004] && found.first?.csrfToken == "legacy-token",
                   "the older language server should still be found")
        }
    }

    static func checkAntigravityLaunchDetails() {
        func buffer(_ count: Int32, _ strings: [String], padding: Int = 5) -> [UInt8] {
            withUnsafeBytes(of: count) { Array($0) } + Array("/bin/agy".utf8)
                + [UInt8](repeating: 0, count: padding) + strings.flatMap { Array($0.utf8) + [0] }
        }
        let details = AntigravityConnection.launchDetails(buffer(3, [
            "agy", "", "ANTIGRAVITY_SERVER_CSRF_TOKEN=argument",
            "HOME=/Users/me", "ANTIGRAVITY_SERVER_CSRF_TOKEN=environment", "",
            "ANTIGRAVITY_SERVER_CSRF_TOKEN=after-environment"
        ]))
        expect(details?.arguments == ["agy", "", "ANTIGRAVITY_SERVER_CSRF_TOKEN=argument"],
               "arguments should keep their count, including empty ones")
        expect(details?.environmentToken == "environment", "the token should come from the environment block only")
        expect(AntigravityConnection.launchDetails(buffer(1, ["agy", "HOME=/", ""]))?.environmentToken == nil,
               "a missing token should stay missing")
        expect(AntigravityConnection.launchDetails([]) == nil && AntigravityConnection.launchDetails(buffer(9, ["agy"])) == nil,
               "truncated process details should be rejected")
    }

    /// Runs the whole path against real processes: discovery, token, request, and quota.
    @MainActor
    static func checkAntigravityDiscovery(now: Date) async {
        let root = FileManager.default.temporaryDirectory.appendingPathComponent("UsageKunCoreCheck-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: root) }
        let ide = root.appendingPathComponent("Antigravity IDE.app/Contents/MacOS/ide")
        let hub = root.appendingPathComponent(".gemini/bin/agy")
        let port = freeLoopbackPort()
        let token = UUID().uuidString
        let process = Process()
        let lifetime = Pipe() // Both stand-ins exit once this end closes, even if a check fails.
        do {
            for copy in [ide, hub] {
                try FileManager.default.createDirectory(at: copy.deletingLastPathComponent(), withIntermediateDirectories: true)
                try FileManager.default.copyItem(at: Bundle.main.executableURL!, to: copy)
            }
            process.executableURL = ide
            process.arguments = ["--fixture-ide", hub.path, String(port)]
            process.environment = ["FIXTURE_TOKEN": token]
            process.standardInput = lifetime
            try process.run()
        } catch {
            expect(false, "the stand-in IDE should start: \(error)")
        }

        var found: [AntigravityConnection] = []
        for _ in 0..<200 where found.isEmpty {
            found = AntigravityConnection.discover().filter { $0.port == port }
            if found.isEmpty { try? await Task.sleep(for: .milliseconds(50)) }
        }
        expect(found.count == 1 && found.first?.csrfToken == token, "a running IDE hub should be discovered with its own token")

        let snapshot = await AntigravityUsageService(discover: { [found] in found }).snapshot(now: now)
        expectClose(snapshot.percent, 100, "the hub's 5-hour limit should be shown")
        expectClose(snapshot.weekly?.percentLeft, 100, "the hub's weekly limit should be shown")
        expect(snapshot.status == .ok && snapshot.resetAt != nil, "a full quota should be ready and keep its reset time")

        let refused = connections(arguments: ["--hub", "--hub-port=\(port)"], token: "wrong-token", ports: [port])
        let unknown = await AntigravityUsageService(discover: { refused }).snapshot(now: now)
        expect(unknown.percent == nil && unknown.status == .unknown, "a refused request must stay unknown")

        try? lifetime.fileHandleForWriting.close()
        process.waitUntilExit()
        let closed = await AntigravityUsageService(discover: { [found] in found }).snapshot(now: now)
        expect(closed.percent == nil && closed.status == .unknown, "a closed IDE must not leave an old value behind")
        let absent = await AntigravityUsageService(discover: { [] }).snapshot(now: now)
        expect(absent.percent == nil && absent.message?.contains("Open Antigravity IDE") == true,
               "without the IDE the card should say what to do")
    }

    static func freeLoopbackPort() -> Int {
        let descriptor = loopbackSocket(port: 0)
        defer { close(descriptor) }
        var address = sockaddr_in()
        var length = socklen_t(MemoryLayout<sockaddr_in>.size)
        _ = withUnsafeMutableBytes(of: &address) {
            getsockname(descriptor, $0.baseAddress!.assumingMemoryBound(to: sockaddr.self), &length)
        }
        return Int(UInt16(bigEndian: address.sin_port))
    }

    static func loopbackSocket(port: Int) -> Int32 {
        let descriptor = socket(AF_INET, SOCK_STREAM, 0)
        var reuse: Int32 = 1
        setsockopt(descriptor, SOL_SOCKET, SO_REUSEADDR, &reuse, socklen_t(MemoryLayout<Int32>.size))
        var address = sockaddr_in()
        address.sin_family = sa_family_t(AF_INET)
        address.sin_port = UInt16(port).bigEndian
        address.sin_addr.s_addr = INADDR_LOOPBACK.bigEndian
        let bound = withUnsafeBytes(of: &address) {
            bind(descriptor, $0.baseAddress!.assumingMemoryBound(to: sockaddr.self), socklen_t($0.count))
        }
        expect(descriptor >= 0 && bound == 0 && listen(descriptor, 8) == 0, "a loopback port should be available")
        return descriptor
    }

    static func runFixtureIDE() -> Never {
        let hub = Process()
        hub.executableURL = URL(fileURLWithPath: CommandLine.arguments[2])
        hub.arguments = ["--hub", "--hub-port=\(CommandLine.arguments[3])", "--app_data_dir=antigravity"]
        hub.environment = ["ANTIGRAVITY_SERVER_CSRF_TOKEN": ProcessInfo.processInfo.environment["FIXTURE_TOKEN"] ?? ""]
        hub.standardInput = FileHandle.standardInput
        try? hub.run()
        hub.waitUntilExit()
        exit(0)
    }

    /// Answers like the hub of Antigravity IDE 2.10.0.
    static func runFixtureHub() -> Never {
        alarm(60)
        Thread.detachNewThread {
            while !FileHandle.standardInput.availableData.isEmpty {}
            exit(0)
        }
        let port = CommandLine.arguments.compactMap { $0.hasPrefix("--hub-port=") ? Int($0.dropFirst(11)) : nil }[0]
        let token = ProcessInfo.processInfo.environment["ANTIGRAVITY_SERVER_CSRF_TOKEN"] ?? ""
        let listener = loopbackSocket(port: port)
        while true {
            let client = FileHandle(fileDescriptor: accept(listener, nil, nil), closeOnDealloc: true)
            var request = ""
            while !request.contains("forceRefresh\":true}") {
                let chunk = client.availableData
                if chunk.isEmpty { break }
                request += String(decoding: chunk, as: UTF8.self)
            }
            let isAllowed = request.hasPrefix("POST /exa.language_server_pb.LanguageServerService/RetrieveUserQuotaSummary ")
                && request.lowercased().contains("x-codeium-csrf-token: \(token.lowercased())\r\n")
            let body = isAllowed ? """
            {"response":{"groups":[
              {"displayName":"Gemini Models","description":"fixture","buckets":[
                {"bucketId":"gemini-weekly","displayName":"Weekly Limit Remaining","window":"weekly","remainingFraction":1,"resetTime":"2027-01-05T17:50:30Z"},
                {"bucketId":"gemini-5h","displayName":"Five Hour Limit Remaining","window":"5h","remainingFraction":1,"resetTime":"2026-12-29T22:50:30Z"}]},
              {"displayName":"Claude and GPT models","description":"fixture","buckets":[
                {"bucketId":"3p-weekly","displayName":"Weekly Limit Remaining","window":"weekly","remainingFraction":0.2},
                {"bucketId":"3p-5h","displayName":"Five Hour Limit Remaining","window":"5h","remainingFraction":0.1}]}
            ],"description":"fixture"}}
            """ : "{\"code\":\"unauthenticated\"}"
            try? client.write(contentsOf: Data("""
            HTTP/1.1 \(isAllowed ? "200 OK" : "401 Unauthorized")\r
            Content-Type: application/json\r
            Content-Length: \(body.utf8.count)\r
            Connection: close\r
            \r
            \(body)
            """.utf8))
        }
    }
}

// MARK: - Refresh cost

extension UsageKunCoreCheck {
    static func checkIncrementalLogReader() {
        let file = FileManager.default.temporaryDirectory.appendingPathComponent("UsageKunCoreCheck-\(UUID().uuidString).jsonl")
        defer { try? FileManager.default.removeItem(at: file) }
        var reader = IncrementalJSONLReader<Int>(key: "usage")
        var decoded = 0
        func read() -> [Int] {
            decoded = 0
            return reader.rows(in: file) { object in
                decoded += 1
                return object["usage"] as? Int
            }
        }
        func append(_ text: String) {
            let handle = try! FileHandle(forWritingTo: file)
            try! handle.seekToEnd()
            try! handle.write(contentsOf: Data(text.utf8))
            try! handle.close()
        }

        expect(read().isEmpty, "a missing log should have no rows")
        // The middle row is larger than the read buffer and has no usage.
        let conversation = "{\"text\":\"\(String(repeating: "x", count: 3_000_000))\"}"
        try! Data("{\"usage\":1}\n\(conversation)\n{\"text\":\"\\\"usage\\\"\"}\n{\"usage\":2}\n".utf8).write(to: file)
        expect(read() == [1, 2] && decoded == 2, "only rows with usage should be decoded")
        expect(read() == [1, 2] && decoded == 0, "an unchanged log must not be decoded again")
        append("{\"usage\":3}\n{\"usa")
        expect(read() == [1, 2, 3] && decoded == 1, "only the appended row should be decoded")
        append("ge\":4}")
        expect(read() == [1, 2, 3, 4], "a complete final row counts before its newline arrives")
        append("\n{\"usage\":5}\n")
        expect(read() == [1, 2, 3, 4, 5], "a final row must not be counted twice once its newline arrives")

        // Claude Code can cut rows off the end and continue in the same file.
        let handle = try! FileHandle(forWritingTo: file)
        try! handle.truncate(atOffset: 0)
        try! handle.write(contentsOf: Data("{\"usage\":7}\n\(conversation)\n\(conversation)\n{\"usage\":8}\n".utf8))
        try! handle.close()
        expect(read() == [7, 8], "a log rewritten in place should be read again from the start")
        try! Data("{\"usage\":9}\n".utf8).write(to: file, options: .atomic)
        expect(read() == [9], "a replaced log should be read again from the start")
        reader.retain([])
        expect(read() == [9] && decoded == 1, "a forgotten log should be read again")
    }

    @MainActor
    static func checkLocalLogsReadOnlyNewRows(now: Date) async {
        let home = FileManager.default.temporaryDirectory.appendingPathComponent("UsageKunCoreCheck-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: home) }
        let projects = home.appendingPathComponent(".claude/projects/fixture")
        let sessions = home.appendingPathComponent(".codex/sessions")
        let stamp = ISO8601DateFormatter().string(from: now.addingTimeInterval(-60))
        func claudeRow(_ id: Int) -> String {
            "{\"timestamp\":\"\(stamp)\",\"requestId\":\"r\(id)\",\"sessionId\":\"s\",\"message\":{\"id\":\"m\(id)\",\"usage\":{\"input_tokens\":200000}}}\n"
        }
        func codexRow(_ used: Int, after seconds: TimeInterval) -> String {
            let time = ISO8601DateFormatter().string(from: now.addingTimeInterval(seconds - 60))
            return "{\"timestamp\":\"\(time)\",\"payload\":{\"type\":\"token_count\",\"rate_limits\":{\"primary\":{\"used_percent\":\(used),\"window_minutes\":300,\"reset_after_seconds\":3600}}}}\n"
        }
        let claudeLog = projects.appendingPathComponent("a.jsonl")
        let codexLog = sessions.appendingPathComponent("a.jsonl")
        for folder in [projects, sessions] {
            try! FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        }
        try! Data(claudeRow(1).utf8).write(to: claudeLog)
        try! Data(codexRow(10, after: 0).utf8).write(to: codexLog)

        let service = LocalLogUsageService(home: home, calibrationStore: ClaudeCalibrationStore(fileURL: home.appendingPathComponent("c.json")))
        service.claudePlanOverride = "pro"
        let first = await service.snapshots(now: now)
        expectClose(first.first { $0.provider == .claude }?.percent, 90, "the first read should count existing Claude rows")
        let codex = first.first { $0.provider == .codex }
        expectClose(codex?.percent, 90, "the first read should use the existing Codex limit")
        expect(codex?.resetAt == now.addingTimeInterval(3540), "a relative reset should count from when it was logged")

        for (log, text) in [(claudeLog, claudeRow(1) + claudeRow(2)), (codexLog, codexRow(40, after: 30))] {
            let handle = try! FileHandle(forWritingTo: log)
            try! handle.seekToEnd()
            try! handle.write(contentsOf: Data(text.utf8))
            try! handle.close()
        }
        let second = await service.snapshots(now: now)
        expectClose(second.first { $0.provider == .claude }?.percent, 80, "appended Claude rows should count once each")
        expectClose(second.first { $0.provider == .codex }?.percent, 60, "an appended Codex limit should replace the older one")

        try! FileManager.default.removeItem(at: claudeLog)
        let third = await service.snapshots(now: now)
        expect(third.first { $0.provider == .claude }?.percent == nil, "a deleted log must stop counting")
    }

    /// The menu bar froze while logs were parsed on the main thread.
    @MainActor
    static func checkRefreshKeepsMainThreadFree(now: Date) async {
        let home = FileManager.default.temporaryDirectory.appendingPathComponent("UsageKunCoreCheck-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: home) }
        do {
            try writeClaudeFixture(home: home, now: now)
        } catch {
            expect(false, "test Claude fixture should be writable: \(error)")
        }
        var mainThreadRan = false
        Task { @MainActor in mainThreadRan = true }
        _ = await LocalLogUsageService(home: home).snapshots(now: now, providers: [.claude])
        expect(mainThreadRan, "reading local logs must leave the main thread free for clicks")

        let readOnMainThread = OSAllocatedUnfairLock<Bool?>(initialState: nil)
        let official = CLIOAuthUsageService(
            home: home,
            session: OfflineProvider.session(),
            keychainWait: .seconds(5),
            readKeychain: { _ in
                let isMain = Thread.isMainThread
                readOnMainThread.withLock { $0 = isMain }
                return .missing
            }
        )
        _ = await official.claudeSnapshot(now: now)
        expect(readOnMainThread.withLock { $0 } == false, "a Keychain prompt must not block the main thread")
    }

    /// What the app does with each answer to macOS's Keychain dialog. The answers and the
    /// sign-ins are made up, so this opens no dialog and changes no permission.
    @MainActor
    static func checkKeychainAnswers(now: Date) async {
        let home = FileManager.default.temporaryDirectory.appendingPathComponent("UsageKunCoreCheck-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: home) }
        func signIn(_ token: String) -> Data {
            Data("{\"claudeAiOauth\":{\"accessToken\":\"\(token)\"}}".utf8)
        }
        let configStore = AppConfigStore(configURL: home.appendingPathComponent("config.json"))
        var config = AppConfig(codexProviderEnabled: false, antigravityProviderEnabled: true)
        config.claudeOfficialUsageEnabled = true
        do {
            try writeClaudeFixture(home: home, now: now)
            try signIn("from-file").write(to: home.appendingPathComponent(".claude/.credentials.json"))
            try configStore.save(config)
        } catch {
            expect(false, "test sign-in fixture should be writable: \(error)")
        }
        let antigravity = antigravitySummary("""
        {"bucketId":"gemini-5h","remainingFraction":0.4},{"bucketId":"gemini-weekly","remainingFraction":0.8}
        """, now: now)!

        let dialogs = OSAllocatedUnfairLock(initialState: 0)
        func service(
            waiting wait: Duration = .seconds(5),
            _ answer: @escaping @Sendable () -> KeychainAnswer
        ) -> CompositeUsageService {
            dialogs.withLock { $0 = 0 }
            OfflineProvider.authorizations.withLock { $0 = [] }
            return CompositeUsageService(
                configStore: configStore,
                localLogService: LocalLogUsageService(
                    home: home,
                    calibrationStore: ClaudeCalibrationStore(fileURL: home.appendingPathComponent("calibration.json"))
                ),
                cliOAuthService: CLIOAuthUsageService(
                    home: home,
                    session: OfflineProvider.session(),
                    keychainWait: wait,
                    readKeychain: { _ in
                        dialogs.withLock { $0 += 1 }
                        return answer()
                    }
                ),
                antigravitySnapshot: { _ in antigravity }
            )
        }
        func claude(_ service: CompositeUsageService) async -> UsageSnapshot {
            let snapshots = await service.snapshots(now: now)
            expect(snapshots.map(\.provider) == [.claude, .antigravity] && snapshots.last == antigravity,
                   "no Keychain answer may affect the other providers")
            return snapshots[0]
        }
        func expectEstimate(_ snapshot: UsageSnapshot, because reason: String) {
            expect(snapshot.localLabel == "Local estimate" && snapshot.percentDisplay.hasPrefix("~"),
                   "a local estimate must be marked as one")
            expect(UsageStore.menuBarEntries(snapshots: [snapshot]).first?.text.hasPrefix("C~") == true,
                   "a local estimate must be marked in the menu bar")
            expect(snapshot.message?.hasPrefix("Official sync unavailable: \(reason)") == true,
                   "the card should first say why the official value is missing")
        }
        func expectOfficial(_ snapshot: UsageSnapshot, signIn token: String) {
            expect(snapshot.localLabel == nil && snapshot.percentDisplay == "70%",
                   "an official value must not be marked as local")
            expect(UsageStore.menuBarEntries(snapshots: [snapshot]).first?.text == "C70",
                   "an official value must not be marked as local in the menu bar")
            expect(OfflineProvider.authorizations.withLock { $0 } == ["Bearer \(token)"],
                   "official usage should be requested once, with the expected sign-in")
        }

        // Not answered yet, then allowed.
        let answered = DispatchSemaphore(value: 0)
        let allowed = KeychainAnswer.item(signIn("from-keychain"))
        let slow = service(waiting: .milliseconds(200)) {
            answered.wait()
            return allowed
        }
        for _ in 0..<2 {
            expectEstimate(await claude(slow), because: "macOS is asking for Keychain access")
        }
        expect(dialogs.withLock { $0 } == 1, "an open Keychain dialog must not be shown a second time")
        expect(OfflineProvider.authorizations.withLock { $0 }.isEmpty, "nothing may be sent before the user answers")
        answered.signal()
        expectOfficial(await claude(slow), signIn: "from-keychain")
        expect(dialogs.withLock { $0 } == 1, "the answer should be used by the next refresh")

        // Allowed straight away.
        expectOfficial(await claude(service { allowed }), signIn: "from-keychain")

        // Denied.
        let refused = service { .denied }
        for _ in 0..<2 {
            expectEstimate(await claude(refused), because: "Keychain access was denied")
        }
        expect(dialogs.withLock { $0 } == 1, "a refusal must not bring the dialog back")
        expect(OfflineProvider.authorizations.withLock { $0 }.isEmpty, "a refused sign-in must not be taken from a file")
        for isOn in [false, true] {
            config.claudeOfficialUsageEnabled = isOn
            try! configStore.save(config)
            let snapshot = await claude(refused)
            expect(snapshot.localLabel == "Local estimate", "a refusal should keep the local estimate")
            expect(dialogs.withLock { $0 } == (isOn ? 2 : 1), "only turning official usage off and on may ask again")
        }

        // No Keychain item, as on older installs that keep the sign-in in a file.
        expectOfficial(await claude(service { .missing }), signIn: "from-file")

        // The Keychain could not be asked, for example because it is locked.
        let locked = service { .unavailable }
        for _ in 0..<2 {
            expectEstimate(await claude(locked), because: "The Keychain is not available")
        }
        expect(dialogs.withLock { $0 } == 2, "a locked Keychain should be tried again")
        expect(OfflineProvider.authorizations.withLock { $0 }.isEmpty, "a locked Keychain must not be worked around")
    }

    /// The official value used to stay away until the next timer after the user allowed access.
    @MainActor
    static func checkLateKeychainAnswer(now: Date) async {
        for (answer, expected) in [
            (KeychainAnswer.item(Data(#"{"claudeAiOauth":{"accessToken":"late"}}"#.utf8)), "70%"),
            (.unavailable, "~100%")
        ] {
            let app = OfflineApp(.claude)
            defer { app.remove() }
            try! writeClaudeFixture(home: app.home, now: Date())
            let answered = DispatchSemaphore(value: 0)
            let service = app.service(keychainWait: .milliseconds(100)) {
                answered.wait()
                return answer
            }
            let store = UsageStore(service: service, configStore: app.configStore)
            service.onLateKeychainAnswer = { [weak store] in store?.refresh() }
            store.refresh()
            while store.isRefreshing { try? await Task.sleep(for: .milliseconds(10)) }
            expect(store.snapshots.first?.localLabel == "Local estimate", "an open dialog should leave the local estimate")

            answered.signal()
            for _ in 0..<100 where store.snapshots.first?.percentDisplay != "70%" {
                try? await Task.sleep(for: .milliseconds(10))
            }
            expect(store.snapshots.first?.percentDisplay == expected,
                   "only a usable late answer should bring the official value without waiting for the timer")
        }
    }

    /// The Claude sign-in expires while Claude Code is closed, but claude.ai keeps using quota.
    @MainActor
    static func checkClaudeFallback(now: Date) async {
        let app = OfflineApp(.claude)
        defer { app.remove() }
        try! writeClaudeFixture(home: app.home, now: now)
        let service = app.service()
        let reset = now.addingTimeInterval(2 * 3600)
        func claude(after minutes: Double, status: Int) async -> UsageSnapshot {
            await app.read(service, at: now.addingTimeInterval(minutes * 60), status: status, body: claudeUsage(reset: reset, now: now))
        }

        let official = await claude(after: 0, status: 200)
        expect(official.percentDisplay == "70%" && official.localLabel == nil, "a current official value must not be marked")

        let failed = await claude(after: 5, status: 500)
        expect(failed.percentDisplay == "~70%", "an estimate must continue from the last official reading, not from local logs alone")
        expect(failed.localLabel == "Estimate" && failed.resetAt == reset && failed.weekly?.percentLeft == 80,
               "an estimate must be marked and keep the official windows")
        expect(failed.message?.hasPrefix("Official sync unavailable: Claude usage endpoint returned HTTP 500. Estimated from") == true,
               "the card should first say why the official value is missing")

        app.append(#"{"timestamp":"\#(isoString(now.addingTimeInterval(360)))","requestId":"r","message":{"id":"m","usage":{"input_tokens":200000}}}"#,
                   to: ".claude/projects/p/session.jsonl")
        let used = await claude(after: 10, status: 500)
        expect(used.percentDisplay == "~60%", "use on this Mac after the reading must lower the estimate")
        let old = await claude(after: 45, status: 500)
        expect(old.percentDisplay == "~60%", "an estimate must not rise above the reading while the same window runs")

        let nextWindow = await claude(after: 121, status: 500)
        expect(nextWindow.localLabel == "Local estimate" && nextWindow.percentDisplay == "~90%",
               "a reading must not outlive its window")

        let idle = await claude(after: 301, status: 500)
        expectUnknown(idle, "without a running local window the quota is unknown, not 100%")
        expect(idle.message?.hasPrefix("Official sync unavailable: Claude usage endpoint returned HTTP 500.") == true,
               "an unknown value should say why")
        let recovered = await claude(after: 305, status: 200)
        expect(recovered.percentDisplay == "70%", "official values must return with the next successful sync")

        for isOn in [false, true] {
            app.setOfficialSync(isOn)
            let snapshot = await claude(after: 5, status: 500)
            expect(snapshot.localLabel == "Local estimate", "turning official sync off must forget its last reading")
        }
    }

    /// Local logs that know of no running window used to show "~100%" here.
    @MainActor
    static func checkClaudeFallbackWithoutLocalUse(now: Date) async {
        let app = OfflineApp(.claude)
        defer { app.remove() }
        try! writeClaudeFixture(home: app.home, now: now.addingTimeInterval(-2 * 86_400))
        let service = app.service()
        func claude(after minutes: Double, status: Int) async -> UsageSnapshot {
            await app.read(service, at: now.addingTimeInterval(minutes * 60), status: status,
                           body: claudeUsage(reset: now.addingTimeInterval(4 * 3600), now: now))
        }

        expectUnknown(await claude(after: 0, status: 500), "a sync that never worked leaves the quota unknown, not 100%")
        let official = await claude(after: 1, status: 200)
        expect(official.percentDisplay == "70%", "the fixture should sync")
        let failed = await claude(after: 20, status: 500)
        expect(failed.percentDisplay == "~70%", "a short outage should not blank the value")
        expectUnknown(await claude(after: 32, status: 500), "an old reading says nothing about use elsewhere")

        app.setOfficialSync(false)
        let local = await claude(after: 33, status: 500)
        expect(local.percentDisplay == "~100%" && local.localLabel == "Local estimate", "local-only mode should stay as it was")
    }

    @MainActor
    static func checkCalibrationNeedsTheSameWindow(now: Date) async {
        // The fixture's first row is half an hour old, so its own window resets in 4 to 4.5 hours.
        for (reset, isLearned) in [(2.0, false), (4.0, true), (4.5, true), (6.0, false)] {
            let app = OfflineApp(.claude)
            defer { app.remove() }
            try! writeClaudeFixture(home: app.home, now: now, scale: 100)
            _ = await app.read(app.service(), at: now, status: 200,
                               body: claudeUsage(reset: now.addingTimeInterval(reset * 3600), now: now))
            expect((app.calibrationStore.load() != nil) == isLearned,
                   "the plan cap may only be learned when both numbers cover the same window (\(reset) h)")
        }
    }

    @MainActor
    static func checkCodexFallback(now: Date) async {
        let app = OfflineApp(.codex)
        defer { app.remove() }
        let reset = now.addingTimeInterval(2 * 3600)
        let weeklyReset = now.addingTimeInterval(3 * 86_400)
        func log(used: Int, weeklyUsed: Int, after minutes: Double) {
            app.append(codexRow(used: used, weeklyUsed: weeklyUsed, at: now.addingTimeInterval(minutes * 60),
                                reset: reset, weeklyReset: weeklyReset), to: ".codex/sessions/s.jsonl")
        }
        app.append(#"{"tokens":{"access_token":"codex"}}"#, to: ".codex/auth.json")
        log(used: 10, weeklyUsed: 10, after: -60)
        let service = app.service()
        func codex(after minutes: Double, status: Int) async -> UsageSnapshot {
            await app.read(service, at: now.addingTimeInterval(minutes * 60), status: status, body: """
            {"rate_limit":{"primary_window":{"used_percent":40,"limit_window_seconds":18000,"reset_at":\(Int(reset.timeIntervalSince1970))},
            "secondary_window":{"used_percent":20,"limit_window_seconds":604800,"reset_at":\(Int(weeklyReset.timeIntervalSince1970))}}}
            """)
        }

        let official = await codex(after: 0, status: 200)
        expect(official.percentDisplay == "60%", "the fixture should sync")
        for minutes in [5.0, 45.0] {
            let snapshot = await codex(after: minutes, status: 500)
            expect(snapshot.percentDisplay == "~60%" && snapshot.localLabel == "Estimate",
                   "an older log record must not replace a newer official reading")
        }
        log(used: 55, weeklyUsed: 88, after: 50)
        let logged = await codex(after: 51, status: 500)
        expect(logged.percentDisplay == "~45%" && logged.localLabel == "Local log",
               "a newer log record should replace the official reading")
        let expired = await codex(after: 121, status: 500)
        expect(expired.percent == nil && expired.percentDisplay == "--%", "an expired logged window is unknown, not 100%")
        expect(expired.weekly?.percentLeft == 12 && expired.localLabel == "Local log" && expired.status == .critical,
               "a weekly window that still runs should stay visible and marked")
    }

    @MainActor
    static func checkCodexIgnoresOtherLimits(now: Date) async {
        let app = OfflineApp(.codex)
        defer { app.remove() }
        let reset = now.addingTimeInterval(3600)
        for (limit, used, minutes) in [("codex", 40, -10.0), ("codex_other", 0, -5.0)] {
            app.append(codexRow(used: used, weeklyUsed: used, at: now.addingTimeInterval(minutes * 60),
                                reset: reset, weeklyReset: reset, limit: limit), to: ".codex/sessions/s.jsonl")
        }
        let service = LocalLogUsageService(home: app.home, calibrationStore: app.calibrationStore)
        let logged = await service.snapshots(now: now, providers: [.codex])
        expectClose(logged.first?.percent, 60, "a separate limit in the session log must not replace the general one")

        var statements = "create table logs(ts integer, ts_nanos integer, target text, feedback_log_body text);"
        for (field, limit, used, seconds) in [
            ("metered_limit_name", "codex", 70, -4), ("metered_limit_name", "codex_other", 1, -3), ("limit_name", "codex_other", 2, -2)
        ] {
            statements += """
            insert into logs values(\(Int(now.timeIntervalSince1970) + seconds), 0, 'codex_api::endpoint::responses_websocket',
            'responses_websocket.stream_request websocket event: {"type":"codex.rate_limits","\(field)":"\(limit)","rate_limits":{"primary":{"used_percent":\(used),"window_minutes":300,"reset_at":\(Int(reset.timeIntervalSince1970))}}}');
            """
        }
        let sqlite = Process()
        sqlite.executableURL = URL(fileURLWithPath: "/usr/bin/sqlite3")
        sqlite.arguments = [app.home.appendingPathComponent(".codex/logs_2.sqlite").path, statements]
        try! sqlite.run()
        sqlite.waitUntilExit()
        let live = await service.snapshots(now: now, providers: [.codex])
        expectClose(live.first?.percent, 30, "a separate live limit must not replace the general one")
    }

    static func checkNotificationsAfterUnknown(now: Date) {
        func snapshot(_ provider: UsageProvider, _ percent: Double?) -> UsageSnapshot {
            UsageSnapshot(provider: provider, status: .ok, used: percent, limit: nil, percent: percent,
                          resetAt: percent.map { _ in now.addingTimeInterval(3600) }, updatedAt: now, message: nil)
        }
        for (provider, events) in [(UsageProvider.claude, 1), (.codex, 1), (.antigravity, 0)] {
            var previous: [UsageSnapshot] = []
            var count = 0
            for percent in [60, nil, nil, 20] as [Double?] {
                let current = [snapshot(provider, percent)]
                count += UsageNotificationPlanner.plan(previous: previous, current: current, alreadyNotified: []).events.count
                previous = UsageNotificationPlanner.baseline(previous: previous, current: current)
            }
            expect(count == events, "\(provider) quota that ran low while it was unknown should be reported \(events) times")
        }
    }

    static func expectUnknown(_ snapshot: UsageSnapshot, _ message: String) {
        expect(snapshot.percentDisplay == "--%" && snapshot.status == .unknown && snapshot.localLabel == nil, message)
        expect(UsageStore.menuBarEntries(snapshots: [snapshot]).first?.percentLeft == nil, message)
    }

    static func claudeUsage(reset: Date, now: Date) -> String {
        #"{"five_hour":{"utilization":30,"resets_at":"\#(isoString(reset))"},"#
            + #""seven_day":{"utilization":20,"resets_at":"\#(isoString(now.addingTimeInterval(3 * 86_400)))"}}"#
    }

    static func codexRow(used: Int, weeklyUsed: Int, at date: Date, reset: Date, weeklyReset: Date, limit: String = "codex") -> String {
        """
        {"timestamp":"\(isoString(date))","payload":{"type":"token_count","rate_limits":{"limit_id":"\(limit)",\
        "primary":{"used_percent":\(used),"window_minutes":300,"resets_at":\(Int(reset.timeIntervalSince1970))},\
        "secondary":{"used_percent":\(weeklyUsed),"window_minutes":10080,"resets_at":\(Int(weeklyReset.timeIntervalSince1970))}}}}
        """
    }
}

/// A home folder with one provider and official sync on, answered by `OfflineProvider`.
@MainActor
private struct OfflineApp {
    let home = FileManager.default.temporaryDirectory.appendingPathComponent("UsageKunCoreCheck-\(UUID().uuidString)")
    let configStore: AppConfigStore
    let calibrationStore: ClaudeCalibrationStore
    let provider: UsageProvider

    init(_ provider: UsageProvider) {
        self.provider = provider
        configStore = AppConfigStore(configURL: home.appendingPathComponent("config.json"))
        calibrationStore = ClaudeCalibrationStore(fileURL: home.appendingPathComponent("calibration.json"))
        setOfficialSync(true)
    }

    func remove() {
        OfflineProvider.answer.withLock { $0 = OfflineProvider.defaultAnswer }
        try? FileManager.default.removeItem(at: home)
    }

    func setOfficialSync(_ isOn: Bool) {
        var config = AppConfig(claudeProviderEnabled: provider == .claude, codexProviderEnabled: provider == .codex,
                               antigravityProviderEnabled: false)
        config.claudePlanOverride = "pro"
        config.claudeOfficialUsageEnabled = isOn
        config.codexOfficialUsageEnabled = isOn
        try! configStore.save(config)
    }

    func service(
        keychainWait: Duration = .seconds(5),
        readKeychain: @escaping @Sendable () -> KeychainAnswer = { .item(Data(#"{"claudeAiOauth":{"accessToken":"token"}}"#.utf8)) }
    ) -> CompositeUsageService {
        CompositeUsageService(
            configStore: configStore,
            localLogService: LocalLogUsageService(home: home, calibrationStore: calibrationStore),
            cliOAuthService: CLIOAuthUsageService(home: home, session: OfflineProvider.session(),
                                                  keychainWait: keychainWait, readKeychain: { _ in readKeychain() })
        )
    }

    func read(_ service: CompositeUsageService, at date: Date, status: Int, body: String) async -> UsageSnapshot {
        OfflineProvider.answer.withLock { $0 = (status, body) }
        let snapshots = await service.snapshots(now: date)
        expect(snapshots.map(\.provider) == [provider], "the fixture should only show its own provider")
        return snapshots[0]
    }

    func append(_ line: String, to path: String) {
        let file = home.appendingPathComponent(path)
        try! FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        let existing = (try? Data(contentsOf: file)) ?? Data()
        try! (existing + Data((existing.isEmpty || existing.last == 10 ? "" : "\n").utf8) + Data((line + "\n").utf8)).write(to: file)
    }
}

/// Answers every request from memory, so no check can reach a provider.
private final class OfflineProvider: URLProtocol {
    static let authorizations = OSAllocatedUnfairLock<[String]>(initialState: [])
    static let defaultAnswer = (status: 200, body: #"{"five_hour":{"utilization":30},"seven_day":{"utilization":20}}"#)
    static let answer = OSAllocatedUnfairLock(initialState: defaultAnswer)

    static func session() -> URLSession {
        let configuration = URLSessionConfiguration.ephemeral
        configuration.protocolClasses = [OfflineProvider.self]
        return URLSession(configuration: configuration)
    }

    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }

    override func startLoading() {
        let authorization = request.value(forHTTPHeaderField: "Authorization") ?? ""
        Self.authorizations.withLock { $0.append(authorization) }
        let answer = Self.answer.withLock { $0 }
        let response = HTTPURLResponse(url: request.url!, statusCode: answer.status, httpVersion: nil, headerFields: nil)!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: Data(answer.body.utf8))
        client?.urlProtocolDidFinishLoading(self)
    }

    override func stopLoading() {}
}

@MainActor
private final class ControlledUsageService: UsageService {
    var callCount = 0
    var pending: [CheckedContinuation<[UsageSnapshot], Never>] = []
    var onRequest: ((Int) -> Void)?

    func snapshots(now: Date) async -> [UsageSnapshot] {
        callCount += 1
        return await withCheckedContinuation { continuation in
            pending.append(continuation)
            onRequest?(callCount)
        }
    }
}
