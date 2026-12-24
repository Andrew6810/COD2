using System.Collections.Generic;
using UnityEditor;

// Pone la escena de Monserrate de primera en Build Settings (si no esta),
// para que "Jugar de nuevo" y el juego compilado la encuentren.
[InitializeOnLoad]
public static class AgregarEscenaAlBuild
{
    const string Ruta = "Assets/Monserrate/Monserrate.unity";

    static AgregarEscenaAlBuild()
    {
        EditorApplication.delayCall += Revisar;
    }

    static void Revisar()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Ruta) == null) return;
        List<EditorBuildSettingsScene> escenas = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        int i = escenas.FindIndex(e => e.path == Ruta);
        if (i == 0 && escenas[0].enabled) return;
        if (i > 0) escenas.RemoveAt(i);
        if (i >= 0 && i == 0) escenas.RemoveAt(0);
        escenas.Insert(0, new EditorBuildSettingsScene(Ruta, true));
        EditorBuildSettings.scenes = escenas.ToArray();
    }
}
