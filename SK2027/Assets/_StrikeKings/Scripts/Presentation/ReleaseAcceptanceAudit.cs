#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor.Build.Reporting;

namespace StrikeKings.Presentation
{
    public enum ReleaseAcceptanceCheck { NotRun, Passed, Failed, Invalid }
    public enum ReleaseAcceptanceOutcome { Pending, Blocked, ControllerDeferred, Passed }

    public sealed class ReleaseAcceptanceReport
    {
        public ReleaseAcceptanceCheck Build { get; }
        public ReleaseAcceptanceCheck EditMode { get; }
        public ReleaseAcceptanceCheck PlayMode { get; }
        public IReadOnlyList<ReleaseAcceptanceCheck> SmokeChecks { get; }
        public ReleaseAcceptanceOutcome Outcome { get; }

        public ReleaseAcceptanceReport(ReleaseAcceptanceCheck build, ReleaseAcceptanceCheck editMode,
            ReleaseAcceptanceCheck playMode, IEnumerable<ReleaseAcceptanceCheck> smokeChecks)
        {
            Build = build;
            EditMode = editMode;
            PlayMode = playMode;
            var checks = (smokeChecks ?? throw new ArgumentNullException(nameof(smokeChecks))).ToArray();
            if (checks.Length != 10) throw new ArgumentException("Ten smoke checks required.", nameof(smokeChecks));
            SmokeChecks = Array.AsReadOnly(checks);
            var all = checks.Concat(new[] { build, editMode, playMode }).ToArray();
            if (all.Any(c => c != ReleaseAcceptanceCheck.NotRun && c != ReleaseAcceptanceCheck.Passed))
                Outcome = ReleaseAcceptanceOutcome.Blocked;
            else if (build != ReleaseAcceptanceCheck.Passed || editMode != ReleaseAcceptanceCheck.Passed ||
                playMode != ReleaseAcceptanceCheck.Passed ||
                checks.Where((c, i) => i != 5).Any(c => c != ReleaseAcceptanceCheck.Passed))
                Outcome = ReleaseAcceptanceOutcome.Pending;
            else Outcome = checks[5] == ReleaseAcceptanceCheck.NotRun
                ? ReleaseAcceptanceOutcome.ControllerDeferred : ReleaseAcceptanceOutcome.Passed;
        }

        public string Describe()
        {
            var lines = new List<string>
            {
                "Strike Kings — local release acceptance audit",
                $"Outcome: {Outcome}",
                $"Build evidence and current output presence: {Build}",
                $"Edit Mode (operator record): {EditMode}",
                $"Play Mode (operator record): {PlayMode}"
            };
            for (int i = 0; i < SmokeChecks.Count; i++)
                lines.Add($"Smoke {i + 1:00}{(i == 5 ? " (physical controllers)" : "")}: {SmokeChecks[i]}");
            if (Outcome == ReleaseAcceptanceOutcome.ControllerDeferred)
                lines.Add("Other recorded checks passed; physical controller testing is still required for full acceptance.");
            lines.Add("Operator attestations are not independently executed tests. This audit is not distribution certification.");
            return string.Join("\n", lines);
        }
    }

    public static class ReleaseAcceptanceAudit
    {
        public const string AutomatedRecordName = "StrikeKings-AutomatedTests.txt";

        public static string CreateAutomatedRecord() =>
            "Strike Kings — automated test operator record\n" +
            "Run the full suites for the current source revision. Mark PASS only after observing success.\n" +
            "EDIT [NOT RUN] Edit Mode count / notes:\n" +
            "PLAY [NOT RUN] Play Mode count / notes:\n" +
            "Source revision / build relationship / date:\n";

        public static ReleaseAcceptanceReport Evaluate(string buildText, string automatedText,
            string smokeText, string outputFolder)
        {
            var build = ReadBuild(buildText, outputFolder);
            var edit = ReadCheck(automatedText, "EDIT");
            var play = ReadCheck(automatedText, "PLAY");
            var smoke = Enumerable.Range(1, 10)
                .Select(i => ReadCheck(smokeText, i.ToString("00", CultureInfo.InvariantCulture)));
            return new ReleaseAcceptanceReport(build, edit, play, smoke);
        }

        // Missing entire records are pending; malformed or duplicate rows are
        // invalid. The human-readable prose following each status is ignored.
        public static ReleaseAcceptanceCheck ReadCheck(string text, string id)
        {
            if (text == null) return ReleaseAcceptanceCheck.NotRun;
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("Check ID required.", nameof(id));
            var pattern = "^" + Regex.Escape(id) + @"(?:\s|$)";
            var rows = Lines(text).Where(line => Regex.IsMatch(line, pattern)).ToArray();
            if (rows.Length != 1) return ReleaseAcceptanceCheck.Invalid;
            var match = Regex.Match(rows[0], "^" + Regex.Escape(id) + @"[ \t]+\[([^\]]+)\](?:[ \t]|$)");
            if (!match.Success) return ReleaseAcceptanceCheck.Invalid;
            switch (match.Groups[1].Value)
            {
                case "PASS": return ReleaseAcceptanceCheck.Passed;
                case "FAIL": return ReleaseAcceptanceCheck.Failed;
                case "NOT RUN":
                case "NOT TESTED": return ReleaseAcceptanceCheck.NotRun;
                default: return ReleaseAcceptanceCheck.Invalid;
            }
        }

        public static ReleaseAcceptanceCheck ReadBuild(string text, string outputFolder)
        {
            if (text == null) return ReleaseAcceptanceCheck.NotRun;
            if (string.IsNullOrWhiteSpace(outputFolder)) return ReleaseAcceptanceCheck.Invalid;
            var lines = Lines(text);
            var results = lines.Where(l => l.StartsWith("Build result:", StringComparison.Ordinal)).ToArray();
            var counts = lines.Where(l => l.StartsWith("Errors:", StringComparison.Ordinal)).ToArray();
            if (results.Length != 1 || counts.Length != 1) return ReleaseAcceptanceCheck.Invalid;
            var match = Regex.Match(counts[0], @"^Errors: ([0-9]+); warnings: ([0-9]+)$");
            if (!match.Success || !int.TryParse(match.Groups[1].Value, NumberStyles.None,
                    CultureInfo.InvariantCulture, out int errors) ||
                !int.TryParse(match.Groups[2].Value, NumberStyles.None,
                    CultureInfo.InvariantCulture, out int warnings))
                return ReleaseAcceptanceCheck.Invalid;
            var resultText = results[0].Substring("Build result:".Length).Trim();
            switch (resultText)
            {
                case "Failed":
                case "Cancelled": return ReleaseAcceptanceCheck.Failed;
                case "Unknown": return ReleaseAcceptanceCheck.Invalid;
                case "Succeeded":
                    return ReleaseWindowsBuildEvidence.Inspect(BuildResult.Succeeded, errors, warnings, outputFolder)
                        .ReadyForSmokeTest ? ReleaseAcceptanceCheck.Passed : ReleaseAcceptanceCheck.Failed;
                default: return ReleaseAcceptanceCheck.Invalid;
            }
        }

        private static string[] Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
    }
}
#endif
