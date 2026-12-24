using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Herramientas > Preparar protagonista
// Importa el modelo de Assets/Protagonista como humanoide (con Read/Write), le arma el material
// con las texturas de Meshy, y se lo pasa al GestorRondas junto con las animaciones de caminar.
public static class PrepararProtagonista
{
    const string Carpeta = "Assets/Protagonista";

    [MenuItem("Herramientas/Preparar protagonista")]
    public static void Menu()
    {
        string ruta = BuscarModelo();
        if (ruta == null)
        {
            EditorUtility.DisplayDialog("Protagonista", "No encontre ningun .fbx en " + Carpeta, "OK");
            return;
        }
        ModelImporter mi = AssetImporter.GetAtPath(ruta) as ModelImporter;
        if (mi == null) return;
        bool cambio = false;
        if (mi.animationType != ModelImporterAnimationType.Human) { mi.animationType = ModelImporterAnimationType.Human; cambio = true; }
        if (mi.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel) { mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel; cambio = true; }
        if (mi.importAnimation) { mi.importAnimation = false; cambio = true; }
        // Read/Write: el juego recorta la malla (brazos para la camara, cuerpo sin cabeza)
        if (!mi.isReadable) { mi.isReadable = true; cambio = true; }
        if (cambio) mi.SaveAndReimport();

        // Tamaño real: que la cabeza quede a ~1.56 m (Mixamo lo devolvio en miniatura)
        GameObject prev = AssetDatabase.LoadAssetAtPath<GameObject>(ruta);
        if (prev != null)
        {
            GameObject tmp = (GameObject)PrefabUtility.InstantiatePrefab(prev);
            tmp.transform.position = Vector3.zero;
            Animator at = tmp.GetComponentInChildren<Animator>();
            Transform cab = at != null && at.isHuman ? at.GetBoneTransform(HumanBodyBones.Head) : null;
            Transform pie = at != null && at.isHuman ? at.GetBoneTransform(HumanBodyBones.LeftFoot) : null;
            // Medir de los pies a la cabeza (el modelo de Meshy tiene el centro en la cintura, no en los pies)
            float alto = cab != null && pie != null ? cab.position.y - pie.position.y : 0f;
            Object.DestroyImmediate(tmp);
            if (alto > 1e-5f && (alto < 1.35f || alto > 1.65f))
            {
                mi.globalScale *= 1.48f / alto;
                mi.SaveAndReimport();
                Debug.Log("[COD2] Protagonista: cabeza estaba a " + alto + " m, escala de importacion ahora " + mi.globalScale);
            }
        }

        // Material con las texturas sueltas de Meshy
        Material mat = ArmarMaterial(ruta);
        if (mat != null)
        {
            GameObject m0 = AssetDatabase.LoadAssetAtPath<GameObject>(ruta);
            bool remap = false;
            foreach (Renderer r in m0.GetComponentsInChildren<Renderer>(true))
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null || m == mat) continue;
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), mat);
                    remap = true;
                }
            if (remap) mi.SaveAndReimport();
        }

        GameObject modelo = AssetDatabase.LoadAssetAtPath<GameObject>(ruta);
        Animator a = modelo != null ? modelo.GetComponentInChildren<Animator>() : null;
        bool humano = a != null && a.avatar != null && a.avatar.isHuman;

        AnimationClip quieto = Clip("Assets/Soldado/Soldado_Quieto.fbx");
        AnimationClip caminar = Clip("Assets/Soldado/Soldado_Caminar.fbx");
        AnimationClip correr = Clip("Assets/Soldado/Soldado_Correr.fbx");

        // Caminata de cinematica (opcional): primer .fbx en Assets/Protagonista/Animaciones
        AnimationClip caminarCine = null;
        const string carpetaAnim = Carpeta + "/Animaciones";
        if (AssetDatabase.IsValidFolder(carpetaAnim))
        {
            string rutaAnim = AssetDatabase.FindAssets("t:Model", new[] { carpetaAnim }).Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(p => p.ToLower().EndsWith(".fbx"));
            if (rutaAnim != null)
            {
                ModelImporter ma = AssetImporter.GetAtPath(rutaAnim) as ModelImporter;
                if (ma != null)
                {
                    bool c2 = false;
                    if (ma.animationType != ModelImporterAnimationType.Human) { ma.animationType = ModelImporterAnimationType.Human; c2 = true; }
                    // Usar el esqueleto (avatar) del protagonista: el archivo de la animacion no viene en pose T
                    // y si se arma su propio avatar las piernas quedan dobladas raro
                    GameObject protaModelo = AssetDatabase.LoadAssetAtPath<GameObject>(ruta);
                    Avatar avProta = AssetDatabase.LoadAllAssetsAtPath(ruta).OfType<Avatar>().FirstOrDefault();
                    // Misma escala de importacion que el protagonista (el archivo de Mixamo viene en las mismas
                    // unidades raras); si no, Unity dice "Bone length ... does not match" y las piernas se doblan
                    ModelImporter mp = AssetImporter.GetAtPath(ruta) as ModelImporter;
                    if (mp != null && Mathf.Abs(ma.globalScale - mp.globalScale) > 0.001f) { ma.globalScale = mp.globalScale; ma.useFileScale = mp.useFileScale; c2 = true; }
                    // Si la animacion se bajo CON SKIN, trae su propia pose T: se usa su propio esqueleto (lo mas confiable)
                    GameObject animGo = AssetDatabase.LoadAssetAtPath<GameObject>(rutaAnim);
                    bool conSkin = animGo != null && animGo.GetComponentInChildren<SkinnedMeshRenderer>(true) != null;
                    if (conSkin)
                    {
                        if (ma.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel) { ma.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel; c2 = true; }
                    }
                    else if (avProta != null && avProta.isHuman)
                    {
                        if (ma.avatarSetup != ModelImporterAvatarSetup.CopyFromOther || ma.sourceAvatar != avProta) { ma.avatarSetup = ModelImporterAvatarSetup.CopyFromOther; ma.sourceAvatar = avProta; c2 = true; }
                    }
                    else if (ma.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel) { ma.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel; c2 = true; }
                    ModelImporterClipAnimation[] cl = ma.clipAnimations.Length > 0 ? ma.clipAnimations : ma.defaultClipAnimations;
                    foreach (var x in cl) { if (!x.loopTime) { x.loopTime = true; c2 = true; } x.lockRootRotation = true; x.lockRootHeightY = true; x.lockRootPositionXZ = true; x.keepOriginalOrientation = true; x.keepOriginalPositionY = true; x.keepOriginalPositionXZ = true; }
                    ma.clipAnimations = cl;
                    ma.SaveAndReimport();
                }
                caminarCine = Clip(rutaAnim);
            }
        }

        foreach (GestorRondas g in Object.FindObjectsByType<GestorRondas>(FindObjectsInactive.Include))
        {
            if (caminarCine != null) g.protagonistaCaminarCinematica = caminarCine;
            g.protagonistaModelo = modelo;
            g.protagonistaQuieto = quieto;
            g.protagonistaCaminar = caminar;
            g.protagonistaCorrer = correr;
            EditorUtility.SetDirty(g);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(g.gameObject.scene);
        }
        Debug.Log("[COD2] Protagonista preparado: " + ruta + (humano ? " (humanoide OK)" : " (OJO: no quedo humanoide)") + (mat != null ? " material OK" : " SIN material"));
        EditorUtility.DisplayDialog("Protagonista", humano
            ? "Listo. El protagonista quedo como humanoide, con texturas y conectado al GestorRondas.\nGuarden la escena (Ctrl+S) y denle Play."
            : "Se importo pero Unity no lo reconocio como humanoide. Avisenle a Claude.", "OK");
    }

    static AnimationClip Clip(string ruta)
    {
        return AssetDatabase.LoadAllAssetsAtPath(ruta).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
    }

    static Material ArmarMaterial(string rutaModelo)
    {
        string[] pngs = Directory.GetFiles(Carpeta, "*.*").Select(p => p.Replace('\\', '/'))
            .Where(p => { string e = Path.GetExtension(p).ToLower(); return e == ".png" || e == ".jpg" || e == ".tga"; }).ToArray();
        if (pngs.Length == 0) return null;
        string Buscar(params string[] claves) => pngs.FirstOrDefault(p => claves.Any(k => Path.GetFileNameWithoutExtension(p).ToLower().EndsWith(k)));
        string normal = Buscar("_normal", "_n");
        string rug = Buscar("_roughness", "_rough");
        string metal = Buscar("_metallic", "_metal");
        string color = pngs.FirstOrDefault(p => p != normal && p != rug && p != metal);
        if (color == null) return null;

        if (normal != null)
        {
            TextureImporter ti = AssetImporter.GetAtPath(normal) as TextureImporter;
            if (ti != null && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
        }

        string rutaMat = Carpeta + "/Protagonista.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(rutaMat);
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, rutaMat); }
        else if (sh != null) mat.shader = sh;
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(color));
        mat.SetColor("_BaseColor", Color.white);
        if (normal != null)
        {
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normal));
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_NORMALMAP");
        }
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Smoothness", 0.2f);
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    public static string BuscarModelo()
    {
        if (!AssetDatabase.IsValidFolder(Carpeta)) return null;
        // Solo los .fbx sueltos en Assets/Protagonista (no los de la subcarpeta Animaciones)
        string[] fbx = AssetDatabase.FindAssets("t:Model", new[] { Carpeta }).Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.ToLower().EndsWith(".fbx") && System.IO.Path.GetDirectoryName(p).Replace('\\', '/') == Carpeta).ToArray();
        if (fbx.Length == 0) return null;
        return fbx.OrderByDescending(p => File.GetLastWriteTime(p)).First();
    }
}
