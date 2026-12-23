using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.FPS.Game;

// Herramienta de editor: pone los brazos animados de la carpeta Assets/Brazos
// en las armas del jugador (Arma_M4 y Arma_M1911).
// Se usa desde: Herramientas > Poner brazos en las armas
// IMPORTANTE: este archivo debe estar dentro de una carpeta llamada "Editor".
public static class CreadorBrazos
{
    const string CarpetaBrazos = "Assets/Brazos";
    const string CarpetaArmas = "Assets/Armas";

    // Animaciones que se repiten en bucle
    static readonly string[] Repetir =
    {
        "idle", "idleEmpty", "aimIdle", "aimIdleEmpty", "walk", "walkEmpty", "sprint", "sprintEmpty",
        "crouchIdle", "crouchIdleEmpty", "crouchWalk", "crouchWalkEmpty", "jumpIdle", "jumpIdleEmpty"
    };

    [MenuItem("Herramientas/Poner brazos en las armas")]
    public static void Crear()
    {
        string informe = "";
        informe += Poner("Arma_M4", "KRT-41", "41") + "\n";
        informe += Poner("Arma_M1911", "HK USP", "USP") + "\n";
        AssetDatabase.SaveAssets();

        EditorUtility.DisplayDialog("Brazos", informe +
            "\nGuarden con Ctrl + S y denle Play.\nR = recargar.", "Listo");
    }

    static string Poner(string nombreArma, string nombreModelo, string pistaTextura)
    {
        string rutaArma = CarpetaArmas + "/" + nombreArma + ".prefab";
        string rutaModelo = CarpetaBrazos + "/" + nombreModelo + ".fbx";

        if (!File.Exists(rutaArma)) return "✗ " + nombreArma + ": no encontré " + rutaArma;
        if (!File.Exists(rutaModelo)) return "✗ " + nombreArma + ": no encontré " + rutaModelo;

        // 1. Configurar las animaciones del modelo
        ModelImporter imp = (ModelImporter)AssetImporter.GetAtPath(rutaModelo);
        imp.importCameras = true;
        ModelImporterClipAnimation[] partes = imp.clipAnimations.Length > 0 ? imp.clipAnimations : imp.defaultClipAnimations;
        foreach (ModelImporterClipAnimation parte in partes)
        {
            parte.loopTime = Repetir.Contains(Corto(parte.name));
        }
        imp.clipAnimations = partes;
        imp.SaveAndReimport();

        AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(rutaModelo)
            .OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__"))
            .ToArray();
        if (clips.Length == 0) return "✗ " + nombreArma + ": el modelo " + nombreModelo + " no tiene animaciones";

        // 2. Controlador de animaciones: un estado por animacion (el script decide cual suena)
        string rutaControlador = CarpetaBrazos + "/Brazos_" + nombreArma + ".controller";
        AssetDatabase.DeleteAsset(rutaControlador);
        AnimatorController controlador = AnimatorController.CreateAnimatorControllerAtPath(rutaControlador);
        AnimatorStateMachine maquina = controlador.layers[0].stateMachine;
        AnimatorState porDefecto = null;
        foreach (AnimationClip clip in clips)
        {
            string nombre = Corto(clip.name);
            if (maquina.states.Any(s => s.state.name == nombre)) continue;
            AnimatorState estado = maquina.AddState(nombre);
            estado.motion = clip;
            if (nombre == "idle") porDefecto = estado;
        }
        if (porDefecto != null) maquina.defaultState = porDefecto;

        // 3. Material con su textura
        Material material = CrearMaterial(nombreModelo, pistaTextura);

        // 4. Ponerlos en el arma
        GameObject raiz = PrefabUtility.LoadPrefabContents(rutaArma);
        try
        {
            WeaponController arma = raiz.GetComponent<WeaponController>();
            if (arma == null) return "✗ " + nombreArma + ": no tiene WeaponController";

            Transform padre = arma.WeaponRoot != null ? arma.WeaponRoot.transform : raiz.transform;

            Transform viejo = padre.Find("Brazos");
            if (viejo != null) Object.DestroyImmediate(viejo.gameObject);

            // Esconder el arma low poly que teniamos antes (los brazos traen la suya)
            foreach (Transform t in raiz.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "ModeloArma") t.gameObject.SetActive(false);
            }

            GameObject modeloAsset = AssetDatabase.LoadAssetAtPath<GameObject>(rutaModelo);
            GameObject brazos = (GameObject)Object.Instantiate(modeloAsset, padre);
            brazos.name = "Brazos";
            brazos.transform.localPosition = Vector3.zero;
            brazos.transform.localRotation = Quaternion.identity;

            Animator animador = brazos.GetComponent<Animator>();
            if (animador == null) animador = brazos.AddComponent<Animator>();
            animador.runtimeAnimatorController = controlador;
            animador.applyRootMotion = false;
            animador.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            foreach (Camera c in brazos.GetComponentsInChildren<Camera>(true)) c.enabled = false;
            foreach (AudioListener al in brazos.GetComponentsInChildren<AudioListener>(true)) Object.DestroyImmediate(al);

            foreach (Renderer r in brazos.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                if (material != null)
                {
                    r.sharedMaterials = Enumerable.Repeat(material, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                }
            }

            BrazosAnimados manejo = raiz.GetComponent<BrazosAnimados>();
            if (manejo == null) manejo = raiz.AddComponent<BrazosAnimados>();
            manejo.animador = animador;
            manejo.brazos = brazos.transform;

            // La municion ya no se recarga sola: ahora hay cargador y tecla R
            arma.AmmoReloadRate = 0f;
            arma.AmmoReloadDelay = 999f;

            PrefabUtility.SaveAsPrefabAsset(raiz, rutaArma);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(raiz);
        }

        return "✓ " + nombreArma + ": brazos " + nombreModelo + " con " + clips.Length + " animaciones";
    }

    static Material CrearMaterial(string nombreModelo, string pistaTextura)
    {
        Texture2D textura = AssetDatabase.FindAssets("t:Texture2D", new[] { CarpetaBrazos })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(r => Path.GetFileNameWithoutExtension(r).Contains(pistaTextura))
            .Select(r => AssetDatabase.LoadAssetAtPath<Texture2D>(r))
            .FirstOrDefault();
        if (textura == null) return null;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) return null;

        string ruta = CarpetaBrazos + "/Material_" + nombreModelo + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(ruta);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, ruta);
        }
        mat.SetTexture("_BaseMap", textura);
        mat.SetFloat("_Smoothness", 0f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static string Corto(string nombre)
    {
        int barra = nombre.LastIndexOf('|');
        return barra >= 0 ? nombre.Substring(barra + 1) : nombre;
    }
}
