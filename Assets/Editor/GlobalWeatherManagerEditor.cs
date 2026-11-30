using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(GlobalWeatherManager))]
public class GlobalWeatherManagerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        GlobalWeatherManager manager = (GlobalWeatherManager)target;

        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("Offline Erosion Pre-Cooking", EditorStyles.boldLabel);

        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button("Pre-Cook Erosion Heightmap (.asset)", GUILayout.Height(30)))
            {
                manager.BakeErosionHeightMapToAsset();
            }
        }

        if (Application.isPlaying)
        {
            EditorGUILayout.HelpBox("Exit Play Mode to bake a new persistent erosion heightmap asset.", MessageType.Info);
        }
    }
}