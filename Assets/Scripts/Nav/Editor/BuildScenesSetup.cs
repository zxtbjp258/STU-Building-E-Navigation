using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// 把分层场景写进 Build Settings，保证出包时以完整 1F-8F 场景为入口。
public static class BuildScenesSetup
{
    static readonly string[] Scenes =
    {
        "Assets/Scenes/Floor12345678.unity",
        "Assets/Scenes/Floor1.unity",
        "Assets/Scenes/Floor2.unity",
        "Assets/Scenes/Floor3.unity",
        "Assets/Scenes/Floor4.unity",
        "Assets/Scenes/Floor5.unity",
        "Assets/Scenes/Floor6.unity",
        "Assets/Scenes/Floor7.unity",
        "Assets/Scenes/Floor8.unity",
        "Assets/Scenes/Floor123.unity",
        "Assets/Scenes/Floor45678.unity",
    };

    [MenuItem("Nav/Register Scenes In Build Settings")]
    public static void Register()
    {
        List<EditorBuildSettingsScene> list = new List<EditorBuildSettingsScene>();
        for (int i = 0; i < Scenes.Length; ++i)
        {
            if (!File.Exists(Scenes[i]))
            {
                Debug.LogWarning("missing scene: " + Scenes[i]);
                continue;
            }

            list.Add(new EditorBuildSettingsScene(Scenes[i], true));
        }

        EditorBuildSettings.scenes = list.ToArray();
        Debug.Log("build settings now hold " + list.Count + " scene(s)");
    }
}
