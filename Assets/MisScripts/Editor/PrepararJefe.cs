using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Herramientas > Preparar jefe
// Deja listo al jefe con lo que pongan en:
//   Assets/Jefe/Jefe.fbx               (el modelo con huesos, y sus texturas al lado)
//   Assets/Jefe/Animaciones/*.fbx      (Jefe_Guardia, Jefe_Correr, Jefe_Combo...)
// Configura todo como humanoide, pone las animaciones "en el sitio", marca cuales
// se repiten, conecta las texturas y se lo pasa al GestorRondas.
public static class PrepararJefe
{
    const string Carpeta = "Assets/Jefe";
    const string RutaModelo = Carpeta + "/Jefe.fbx";
    const string CarpetaAnim = Carpeta + "/Animaciones";

    static readonly string[] enBucle = { "guardia", "correr", "aturdido" };
    static readonly string[] necesarias = { "Jefe_Guardia", "Jefe_Correr", "Jefe_Combo", "Jefe_Aturdido" };
    static readonly string[] todas =
    {
        "Jefe_Guardia", "Jefe_Correr", "Jefe_Dash", "Jefe_EsquivarIzq", "Jefe_EsquivarDer", "Jefe_Combo", "Jefe_GolpeFuerte",
        "Jefe_Patada", "Jefe_Pisoton", "Jefe_Aturdido", "Jefe_Golpeado", "Jefe_Provocar", "Jefe_Morir"
    };

    [MenuItem("Herramientas/Preparar jefe")]
    static void Menu()
    {
        if (!AssetDatabase.IsValidFolder(Carpeta)) AssetDatabase.CreateFolder("Assets", "Jefe");
        if (!AssetDatabase.IsValidFolder(CarpetaAnim)) AssetDatabase.CreateFolder(Carpeta, "Animaciones");

        if (!File.Exists(RutaModelo))
        {
            EditorUtility.DisplayDialog("Jefe", "No encontre Assets/Jefe/Jefe.fbx.\n\nPongan ahi el modelo con huesos (y sus texturas al lado) y vuelvan a darle.", "OK");
            return;
        }

        // 1. Modelo
        ModelImporter mi = AssetImporter.GetAtPath(RutaModelo) as ModelImporter;
        mi.animationType = ModelImporterAnimationType.Human;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.importAnimation = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        mi.SaveAndReimport();

        string carpetaTex = Carpeta + "/Jefe_Texturas";
        if (!AssetDatabase.IsValidFolder(carpetaTex))
        {
            AssetDatabase.CreateFolder(Carpeta, "Jefe_Texturas");
            mi.ExtractTextures(carpetaTex);
            AssetDatabase.Refresh();
        }
        PrepararPersonajes.ConectarTexturas(RutaModelo, carpetaTex);

        Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(RutaModelo).OfType<Avatar>().FirstOrDefault();
        if (avatar == null || !avatar.isValid || !avatar.isHuman)
        {
            EditorUtility.DisplayDialog("Jefe", "Unity no reconocio el modelo como humano.\n\nRevisen que lo hayan bajado con huesos (Rig) y en pose T o A.", "OK");
            return;
        }

        // 2. Animaciones
        List<AnimationClip> clips = new List<AnimationClip>();
        List<string> problemas = new List<string>();
        string[] archivos = Directory.GetFiles(CarpetaAnim, "*.fbx").Select(f => f.Replace('\\', '/')).ToArray();
        for (int i = 0; i < archivos.Length; i++)
        {
            EditorUtility.DisplayProgressBar("Jefe", Path.GetFileName(archivos[i]), (i + 0.5f) / Mathf.Max(1, archivos.Length));
            AnimationClip c = PrepararAnimacion(archivos[i], avatar, problemas);
            if (c != null) clips.Add(c);
        }
        EditorUtility.ClearProgressBar();

        // 3. Pasarselo al GestorRondas de la escena abierta
        GestorRondas g = Object.FindAnyObjectByType<GestorRondas>();
        if (g != null)
        {
            g.jefeModelo = AssetDatabase.LoadAssetAtPath<GameObject>(RutaModelo);
            g.jefeAnimaciones = clips.ToArray();
            EditorUtility.SetDirty(g);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(g.gameObject.scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
        }

        HashSet<string> tiene = new HashSet<string>(clips.Select(c => c.name.ToLower()));
        List<string> faltan = todas.Where(n => !tiene.Contains(n.ToLower())).ToList();
        List<string> faltanNecesarias = necesarias.Where(n => !tiene.Contains(n.ToLower())).ToList();

        string msg = "Modelo listo.\nAnimaciones listas: " + clips.Count + " de " + todas.Length + ".";
        if (faltanNecesarias.Count > 0) msg += "\n\nFALTAN LAS IMPORTANTES:\n- " + string.Join("\n- ", faltanNecesarias);
        else if (faltan.Count > 0) msg += "\n\nFaltan (opcionales, el jefe usa otra en su lugar):\n- " + string.Join("\n- ", faltan);
        if (problemas.Count > 0) msg += "\n\nCon problemas:\n- " + string.Join("\n- ", problemas);
        if (g == null) msg += "\n\nOJO: abran la escena del juego y vuelvan a darle para que el GestorRondas lo reciba.";
        else msg += "\n\nEl jefe sale cada " + g.rondaJefe + " rondas (se cambia en el GestorRondas).";
        EditorUtility.DisplayDialog("Jefe", msg, "¡Vamos!");
    }

    static AnimationClip PrepararAnimacion(string ruta, Avatar avatar, List<string> problemas)
    {
        ModelImporter mi = AssetImporter.GetAtPath(ruta) as ModelImporter;
        if (mi == null) { problemas.Add(Path.GetFileName(ruta) + ": no es un modelo"); return null; }

        string nombre = Path.GetFileNameWithoutExtension(ruta);
        mi.animationType = ModelImporterAnimationType.Human;
        mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
        mi.sourceAvatar = avatar;
        mi.importAnimation = true;
        mi.materialImportMode = ModelImporterMaterialImportMode.None;
        mi.SaveAndReimport();

        ModelImporterClipAnimation[] clips = mi.defaultClipAnimations;
        if (clips == null || clips.Length == 0) { problemas.Add(nombre + ": no trae animacion"); return null; }

        // Una sola animacion por archivo, con el nombre del archivo, en el sitio
        ModelImporterClipAnimation c = clips[0];
        c.name = nombre;
        bool bucle = enBucle.Any(b => nombre.ToLower().Contains(b));
        c.loopTime = bucle;
        c.loopPose = bucle;
        c.lockRootRotation = true;
        c.keepOriginalOrientation = true;
        c.lockRootHeightY = true;
        c.keepOriginalPositionY = true;
        c.heightFromFeet = false;
        c.lockRootPositionXZ = true;
        c.keepOriginalPositionXZ = true;
        mi.clipAnimations = new[] { c };
        mi.SaveAndReimport();

        AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(ruta).OfType<AnimationClip>()
            .FirstOrDefault(a => !a.name.StartsWith("__preview__"));
        if (clip == null) problemas.Add(nombre + ": no pude leer la animacion");
        return clip;
    }
}
