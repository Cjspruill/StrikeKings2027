#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor.Build.Reporting;

namespace StrikeKings.Presentation
{
    public sealed class ReleaseWindowsBuildEvidence
    {
        public const string ExecutableName = "StrikeKings.exe";
        public const string DataDirectoryName = "StrikeKings_Data";
        public const string ReportName = "StrikeKings-BuildEvidence.txt";
        public const string ChecklistName = "StrikeKings-PlayerSmokeTest.txt";

        public BuildResult Result { get; }
        public int Errors { get; }
        public int Warnings { get; }
        public bool ExecutableExists { get; }
        public bool DataDirectoryExists { get; }
        public bool UnityPlayerExists { get; }

        public bool ReadyForSmokeTest => Result == BuildResult.Succeeded && Errors == 0 &&
            ExecutableExists && DataDirectoryExists && UnityPlayerExists;

        public ReleaseWindowsBuildEvidence(BuildResult result, int errors, int warnings,
            bool executableExists, bool dataDirectoryExists, bool unityPlayerExists)
        {
            Result = result;
            Errors = errors;
            Warnings = warnings;
            ExecutableExists = executableExists;
            DataDirectoryExists = dataDirectoryExists;
            UnityPlayerExists = unityPlayerExists;
        }

        public static ReleaseWindowsBuildEvidence Inspect(BuildResult result, int errors, int warnings, string folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) throw new ArgumentException("Build folder required.", nameof(folder));
            return new ReleaseWindowsBuildEvidence(result, errors, warnings,
                File.Exists(Path.Combine(folder, ExecutableName)),
                Directory.Exists(Path.Combine(folder, DataDirectoryName)),
                File.Exists(Path.Combine(folder, "UnityPlayer.dll")));
        }

        public string Describe()
        {
            var result = new StringBuilder();
            result.AppendLine($"Build result: {Result}");
            result.AppendLine($"Errors: {Errors}; warnings: {Warnings}");
            result.AppendLine($"{ExecutableName}: {(ExecutableExists ? "present" : "missing")}");
            result.AppendLine($"{DataDirectoryName}: {(DataDirectoryExists ? "present" : "missing")}");
            result.AppendLine($"UnityPlayer.dll: {(UnityPlayerExists ? "present" : "missing")}");
            result.AppendLine($"Ready for manual smoke test: {(ReadyForSmokeTest ? "YES" : "NO")}");
            result.AppendLine("Standalone player smoke test: NOT RUN.");
            return result.ToString();
        }

        public static string CreateChecklist() =>
            "STRIKE KINGS — STANDALONE WINDOWS PLAYER SMOKE TEST\n" +
            "Mark each item PASS, FAIL or NOT RUN. Retain notes and Player.log when investigating failures.\n" +
            "01 [NOT RUN] Launch StrikeKings.exe directly; release setup appears, not Development scene.\n" +
            "02 [NOT RUN] Check text, fighter choices, settings and buttons at normal window size; no clipping.\n" +
            "03 [NOT RUN] Start Player vs AI with keyboard/mouse; play a turn and verify visible state changes.\n" +
            "04 [NOT RUN] Complete a match; inspect result and return to setup or rematch.\n" +
            "05 [NOT RUN] Start local two-player; verify hand concealment and input ownership across turns.\n" +
            "06 [NOT RUN] If controllers are available, pair them; verify menu and match input.\n" +
            "07 [NOT RUN] Request leave, cancel, re-request and confirm with the intended device.\n" +
            "08 [NOT RUN] Alt-tab and return; verify input remains usable and no stale action occurs.\n" +
            "09 [NOT RUN] Close the player, relaunch and verify a fresh setup without retained match state.\n" +
            "10 [NOT RUN] Review Player.log for unexpected exceptions/errors and record environment details.\n" +
            "\nOS / hardware / input devices:\nNotes:\nOverall smoke result: NOT RUN\n";
    }
}
#endif
