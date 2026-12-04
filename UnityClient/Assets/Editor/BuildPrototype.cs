using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Perimeter
{
    public static class BuildPrototype
    {
        private const string ScenePath = "Assets/Scenes/Prototype.unity";

        [MenuItem("Perimeter/Open Prototype")]
        public static void Open()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            EnsureScene();
            EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("Perimeter/Build Web")]
        public static void BuildWeb()
        {
            EnsureScene();
            PlayerSettings.productName = "Периметр";
            PlayerSettings.companyName = "Perimeter";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.template = "PROJECT:Perimeter";
            PlayerSettings.WebGL.dataCaching = false;

            var buildPath = Environment.GetEnvironmentVariable("PERIMETER_WEB_BUILD");
            if (string.IsNullOrEmpty(buildPath))
                buildPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Build/Web"));

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                target = BuildTarget.WebGL,
                locationPathName = buildPath
            });

            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException($"Unity Web build: {report.summary.result}");
        }

        private static void EnsureScene()
        {
            if (File.Exists(ScenePath))
                return;

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Prototype", typeof(PrototypeBootstrap));
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new IOException($"Cannot save {ScenePath}");

            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}
