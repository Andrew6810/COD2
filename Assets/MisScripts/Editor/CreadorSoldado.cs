using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using Unity.FPS.AI;
using Unity.FPS.Game;

// Herramienta de editor: configura el soldado de Mixamo y crea el
// enemigo "Enemy_Soldado" a partir del robot de la plantilla.
// Se usa desde el menu de arriba: Herramientas > Crear soldado enemigo.
// IMPORTANTE: este archivo debe estar dentro de una carpeta llamada "Editor".
public static class CreadorSoldado
{
    const string Carpeta = "Assets/Soldado";
    const string Modelo = Carpeta + "/Soldado.fbx";

    // En este orden: quieto, caminar, correr, disparar, morir
    static readonly string[] Animaciones =
    {
        "Soldado_Quieto", "Soldado_Caminar", "Soldado_Correr", "Soldado_Disparar", "Soldado_Morir"
    };

    [MenuItem("Herramientas/Crear soldado enemigo")]
    public static void Crear()
    {
        // 1. Revisar que esten todos los archivos
        if (!File.Exists(Modelo))
        {
            Error("No encontré el archivo " + Modelo + ".\nRevisen que el soldado se llame exactamente 'Soldado' y esté en la carpeta Assets/Soldado.");
            return;
        }
        foreach (string nombre in Animaciones)
        {
            if (!File.Exists(Carpeta + "/" + nombre + ".fbx"))
            {
                Error("No encontré la animación '" + nombre + "' en la carpeta Assets/Soldado.\nRevisen que el archivo se llame exactamente así.");
                return;
            }
        }

        // 2. Configurar el modelo como humanoide
        ModelImporter importadorModelo = (ModelImporter)AssetImporter.GetAtPath(Modelo);
        importadorModelo.animationType = ModelImporterAnimationType.Human;
        importadorModelo.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importadorModelo.SaveAndReimport();

        // Sacar las texturas del modelo y volverlo a cargar para que
        // los materiales las encuentren
        string carpetaTexturas = Carpeta + "/Texturas";
        if (!Directory.Exists(carpetaTexturas)) Directory.CreateDirectory(carpetaTexturas);
        importadorModelo = (ModelImporter)AssetImporter.GetAtPath(Modelo);
        importadorModelo.ExtractTextures(carpetaTexturas);
        AssetDatabase.Refresh();
        importadorModelo = (ModelImporter)AssetImporter.GetAtPath(Modelo);
        importadorModelo.SaveAndReimport();

        ConfigurarMateriales(carpetaTexturas);

        Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(Modelo).OfType<Avatar>().FirstOrDefault();
        if (avatar == null || !avatar.isHuman)
        {
            Error("Unity no pudo reconocer el esqueleto del soldado.\nPrueben descargando otro personaje de Mixamo.");
            return;
        }

        // 3. Configurar las animaciones
        AnimationClip[] clips = new AnimationClip[Animaciones.Length];
        for (int i = 0; i < Animaciones.Length; i++)
        {
            string ruta = Carpeta + "/" + Animaciones[i] + ".fbx";
            ModelImporter imp = (ModelImporter)AssetImporter.GetAtPath(ruta);
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            imp.sourceAvatar = avatar;
            imp.SaveAndReimport();

            bool repetir = Animaciones[i] != "Soldado_Morir";
            ModelImporterClipAnimation[] partes = imp.defaultClipAnimations;
            foreach (ModelImporterClipAnimation parte in partes)
            {
                parte.loopTime = repetir;
                // "Bake into pose": el cuerpo se mueve en la animacion pero
                // no se desplaza solo; a donde va lo decide la IA.
                parte.lockRootRotation = true;
                parte.keepOriginalOrientation = true;
                parte.lockRootHeightY = true;
                parte.keepOriginalPositionY = true;
                parte.lockRootPositionXZ = true;
                parte.keepOriginalPositionXZ = true;
            }
            imp.clipAnimations = partes;
            imp.SaveAndReimport();

            clips[i] = AssetDatabase.LoadAllAssetsAtPath(ruta)
                .OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__"));

            if (clips[i] == null)
            {
                Error("El archivo " + Animaciones[i] + " no tiene animación adentro.\nVuelvan a descargarlo de Mixamo.");
                return;
            }
        }

        // 4. Crear el controlador de animaciones
        string rutaControlador = Carpeta + "/Soldado.controller";
        AssetDatabase.DeleteAsset(rutaControlador);
        AnimatorController controlador = AnimatorController.CreateAnimatorControllerAtPath(rutaControlador);
        controlador.AddParameter("Velocidad", AnimatorControllerParameterType.Float);
        controlador.AddParameter("Atacando", AnimatorControllerParameterType.Bool);
        controlador.AddParameter("Morir", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine maquina = controlador.layers[0].stateMachine;

        BlendTree arbol;
        AnimatorState moverse = controlador.CreateBlendTreeInController("Moverse", out arbol, 0);
        arbol.blendType = BlendTreeType.Simple1D;
        arbol.blendParameter = "Velocidad";
        arbol.useAutomaticThresholds = false;
        arbol.AddChild(clips[0], 0f);   // quieto
        arbol.AddChild(clips[1], 1.5f); // caminar
        arbol.AddChild(clips[2], 4f);   // correr
        maquina.defaultState = moverse;

        AnimatorState disparar = maquina.AddState("Disparar");
        disparar.motion = clips[3];

        AnimatorState morir = maquina.AddState("Morir");
        morir.motion = clips[4];

        AnimatorStateTransition aDisparar = moverse.AddTransition(disparar);
        aDisparar.hasExitTime = false;
        aDisparar.duration = 0.15f;
        aDisparar.AddCondition(AnimatorConditionMode.If, 0f, "Atacando");

        AnimatorStateTransition aMoverse = disparar.AddTransition(moverse);
        aMoverse.hasExitTime = false;
        aMoverse.duration = 0.2f;
        aMoverse.AddCondition(AnimatorConditionMode.IfNot, 0f, "Atacando");

        AnimatorStateTransition aMorir = maquina.AddAnyStateTransition(morir);
        aMorir.hasExitTime = false;
        aMorir.duration = 0.1f;
        aMorir.canTransitionToSelf = false;
        aMorir.AddCondition(AnimatorConditionMode.If, 0f, "Morir");

        AssetDatabase.SaveAssets();

        // 5. Crear el enemigo soldado a partir del robot de la plantilla
        string rutaRobot = AssetDatabase.FindAssets("Enemy_HoverBot t:Prefab")
            .Select(AssetDatabase.GUIDToAssetPath)
            .FirstOrDefault(r => Path.GetFileNameWithoutExtension(r) == "Enemy_HoverBot");
        if (string.IsNullOrEmpty(rutaRobot))
        {
            Error("No encontré el prefab Enemy_HoverBot de la plantilla.");
            return;
        }
        GameObject prefabRobot = AssetDatabase.LoadAssetAtPath<GameObject>(rutaRobot);

        GameObject copia = (GameObject)Object.Instantiate(prefabRobot);
        copia.name = "Enemy_Soldado";

        // Esconder el cuerpo del robot (el cerebro y el arma siguen funcionando)
        foreach (Renderer r in copia.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        foreach (Light l in copia.GetComponentsInChildren<Light>(true)) l.enabled = false;

        // Sin explosion de robot al morir. No se puede dejar vacio porque el
        // codigo de la plantilla siempre la crea, asi que ponemos un efecto
        // vacio que no se ve.
        string rutaSinEfecto = Carpeta + "/SinEfecto.prefab";
        GameObject sinEfecto = AssetDatabase.LoadAssetAtPath<GameObject>(rutaSinEfecto);
        if (sinEfecto == null)
        {
            GameObject vacio = new GameObject("SinEfecto");
            sinEfecto = PrefabUtility.SaveAsPrefabAsset(vacio, rutaSinEfecto);
            Object.DestroyImmediate(vacio);
        }
        EnemyController controladorEnemigo = copia.GetComponent<EnemyController>();
        if (controladorEnemigo != null) controladorEnemigo.DeathVfx = sinEfecto;

        NavMeshAgent agente = copia.GetComponent<NavMeshAgent>();
        float altura = agente != null ? agente.baseOffset : 0f;

        // Poner el cuerpo del soldado
        GameObject modeloAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Modelo);
        GameObject modelo = (GameObject)Object.Instantiate(modeloAsset, copia.transform);
        modelo.name = "ModeloSoldado";
        modelo.transform.localPosition = new Vector3(0f, -altura, 0f);
        modelo.transform.localRotation = Quaternion.identity;
        modelo.transform.localScale = Vector3.one;

        Animator animador = modelo.GetComponent<Animator>();
        if (animador == null) animador = modelo.AddComponent<Animator>();
        animador.runtimeAnimatorController = controlador;
        animador.avatar = avatar;
        animador.applyRootMotion = false;
        animador.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        // Zona donde le pegan las balas, del tamano de una persona
        GameObject zonaGolpe = new GameObject("HitboxSoldado");
        zonaGolpe.transform.SetParent(copia.transform, false);
        zonaGolpe.layer = copia.layer;
        CapsuleCollider capsula = zonaGolpe.AddComponent<CapsuleCollider>();
        capsula.center = new Vector3(0f, 0.9f - altura, 0f);
        capsula.height = 1.8f;
        capsula.radius = 0.35f;
        zonaGolpe.AddComponent<Damageable>();

        AnimadorSoldado animadorSoldado = copia.AddComponent<AnimadorSoldado>();
        animadorSoldado.animador = animador;

        string rutaPrefab = Carpeta + "/Enemy_Soldado.prefab";
        GameObject guardado = PrefabUtility.SaveAsPrefabAsset(copia, rutaPrefab);
        Object.DestroyImmediate(copia);

        Selection.activeObject = guardado;
        EditorGUIUtility.PingObject(guardado);

        EditorUtility.DisplayDialog("¡Soldado listo!",
            "Se creó el enemigo 'Enemy_Soldado' en la carpeta Assets/Soldado.\n\n" +
            "Ahora pónganlo en la lista 'Prefabs Enemigos' del GestorRondas.", "Listo");
    }

    // Mixamo trae las texturas pero los materiales no quedan conectados.
    // Aqui creamos materiales nuevos (URP) y les ponemos sus texturas.
    // Las texturas de Mixamo se llaman algo como Ch49_1001_Diffuse, Ch49_1001_Normal...
    // body1 usa las 1001, body2 las 1002, y asi.
    static void ConfigurarMateriales(string carpetaTexturas)
    {
        string carpetaMateriales = Carpeta + "/Materiales";
        if (!Directory.Exists(carpetaMateriales)) Directory.CreateDirectory(carpetaMateriales);

        string[] rutasTexturas = AssetDatabase.FindAssets("t:Texture2D", new[] { carpetaTexturas })
            .Select(AssetDatabase.GUIDToAssetPath)
            .ToArray();
        if (rutasTexturas.Length == 0)
        {
            Debug.LogWarning("Crear soldado: no hay texturas en " + carpetaTexturas + ". El soldado va a quedar sin texturas.");
            return;
        }

        // Marcar los mapas "Normal" como normal maps
        foreach (string ruta in rutasTexturas)
        {
            if (!Path.GetFileNameWithoutExtension(ruta).ToLower().Contains("normal")) continue;
            TextureImporter ti = AssetImporter.GetAtPath(ruta) as TextureImporter;
            if (ti != null && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.SaveAndReimport();
            }
        }

        // Codigos de los grupos de texturas (1001, 1002, ...)
        string[] codigos = rutasTexturas
            .Select(r => Path.GetFileNameWithoutExtension(r))
            .Select(n => System.Text.RegularExpressions.Regex.Match(n, @"_(\d{4})_").Groups[1].Value)
            .Where(c => !string.IsNullOrEmpty(c))
            .Distinct()
            .OrderBy(c => c)
            .ToArray();

        Shader shaderLit = Shader.Find("Universal Render Pipeline/Lit");
        if (shaderLit == null)
        {
            Debug.LogWarning("Crear soldado: no encontre el shader URP/Lit.");
            return;
        }

        GameObject modeloAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Modelo);
        string[] nombresMateriales = modeloAsset.GetComponentsInChildren<Renderer>(true)
            .SelectMany(r => r.sharedMaterials)
            .Where(m => m != null)
            .Select(m => m.name)
            .Distinct()
            .ToArray();

        ModelImporter imp = (ModelImporter)AssetImporter.GetAtPath(Modelo);

        foreach (string nombreMat in nombresMateriales)
        {
            // Si el material ya existe (por ejemplo, porque lo arreglaron a mano),
            // no lo tocamos: solo lo volvemos a conectar al modelo.
            string rutaExistente = carpetaMateriales + "/" + nombreMat + ".mat";
            Material existente = AssetDatabase.LoadAssetAtPath<Material>(rutaExistente);
            if (existente != null)
            {
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), nombreMat), existente);
                continue;
            }

            // Escoger el grupo de texturas: body1 -> 1001, body2 -> 1002, el resto -> el ultimo grupo
            string codigo = codigos.Length > 0 ? codigos[codigos.Length - 1] : "";
            System.Text.RegularExpressions.Match numero = System.Text.RegularExpressions.Regex.Match(nombreMat, @"(\d+)$");
            if (numero.Success && !nombreMat.ToLower().Contains("eyelash"))
            {
                string candidato = (1000 + int.Parse(numero.Groups[1].Value)).ToString();
                if (codigos.Contains(candidato)) codigo = candidato;
            }

            Texture2D difusa = BuscarTextura(rutasTexturas, codigo, "diffuse", "basecolor", "albedo");
            Texture2D normal = BuscarTextura(rutasTexturas, codigo, "normal");

            Material mat = new Material(shaderLit);
            mat.name = nombreMat;
            if (difusa != null) mat.SetTexture("_BaseMap", difusa);
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.EnableKeyword("_NORMALMAP");
            }
            mat.SetFloat("_Smoothness", 0f);

            // Las pestanas necesitan transparencia recortada
            if (nombreMat.ToLower().Contains("eyelash") || nombreMat.ToLower().Contains("hair"))
            {
                mat.SetFloat("_AlphaClip", 1f);
                mat.SetFloat("_Cutoff", 0.5f);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetFloat("_Cull", 0f); // ver por los dos lados
            }

            string rutaMat = carpetaMateriales + "/" + nombreMat + ".mat";
            AssetDatabase.DeleteAsset(rutaMat);
            AssetDatabase.CreateAsset(mat, rutaMat);

            imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), nombreMat), mat);
        }

        AssetDatabase.SaveAssets();
        imp.SaveAndReimport();
    }

    static Texture2D BuscarTextura(string[] rutas, string codigo, params string[] palabras)
    {
        foreach (string ruta in rutas)
        {
            string nombre = Path.GetFileNameWithoutExtension(ruta).ToLower();
            if (!string.IsNullOrEmpty(codigo) && !nombre.Contains(codigo)) continue;
            if (palabras.Any(p => nombre.Contains(p)))
            {
                return AssetDatabase.LoadAssetAtPath<Texture2D>(ruta);
            }
        }
        return null;
    }

    static void Error(string mensaje)
    {
        Debug.LogError("Crear soldado: " + mensaje.Replace("\n", " "));
        EditorUtility.DisplayDialog("No se pudo crear el soldado", mensaje, "OK");
    }
}
