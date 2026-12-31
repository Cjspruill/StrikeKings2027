#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace StrikeKings.Presentation
{
    public static class ReleaseAcceptanceAuditMenu
    {
        [MenuItem("Tools/Strike Kings/Release Build/Audit Local Build Acceptance")]
        private static void Audit()
        {
            string folder = EditorUtility.OpenFolderPanel("Select the existing Strike Kings local build folder",
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "");
            if (string.IsNullOrEmpty(folder)) return;
            try
            {
                string buildPath = Path.Combine(folder, ReleaseWindowsBuildEvidence.ReportName);
                string smokePath = Path.Combine(folder, ReleaseWindowsBuildEvidence.ChecklistName);
                string automatedPath = Path.Combine(folder, ReleaseAcceptanceAudit.AutomatedRecordName);
                if (!File.Exists(buildPath) && !File.Exists(smokePath))
                {
                    EditorUtility.DisplayDialog("Release acceptance", "Choose the generated build output folder.", "OK");
                    return;
                }
                if (!File.Exists(automatedPath) && EditorUtility.DisplayDialog("Automated test record",
                    "Create a pending Edit/Play Mode record in this build folder? Edit it after running your tests.",
                    "Create", "Skip"))
                {
                    using (var stream = new FileStream(automatedPath, FileMode.CreateNew, FileAccess.Write))
                    using (var writer = new StreamWriter(stream))
                        writer.Write(ReleaseAcceptanceAudit.CreateAutomatedRecord());
                }
                var report = ReleaseAcceptanceAudit.Evaluate(ReadIfExists(buildPath),
                    ReadIfExists(automatedPath), ReadIfExists(smokePath), folder);
                Debug.Log(report.Describe());
                EditorUtility.DisplayDialog("Release acceptance", $"Outcome: {report.Outcome}\n" +
                    "See Console for each check. No test results or build files were changed.", "OK");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Release acceptance", "Audit was interrupted. See Console.", "OK");
            }
        }

        private static string ReadIfExists(string path) => File.Exists(path) ? File.ReadAllText(path) : null;
    }
}
#endif
