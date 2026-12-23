using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

// Herramienta de editor: crea las armas del jugador (M4 y M1911) usando el
// "cerebro" del arma de la plantilla y el modelo del paquete Low Poly Weapons.
// Se usa desde: Herramientas > Crear armas del jugador
// IMPORTANTE: este archivo debe estar dentro de una carpeta llamada "Editor".
public static class CreadorArmas
{
    const string Carpeta = "Assets/Armas";

    [MenuItem("Herramientas/Crear armas del jugador")]
    public static void Crear()
    {
        PlayerWeaponsManager armasJugador = Object.FindAnyObjectByType<PlayerWeaponsManager>();
        if (armasJugador == null)
        {
            Error("No encontré al jugador en la escena abierta.\nAbran la escena Rondas y vuelvan a intentar.");
            return;
        }
        if (armasJugador.StartingWeapons == null || armasJugador.StartingWeapons.Count == 0 ||
            armasJugador.StartingWeapons[0] == null)
        {
            Error("El jugador no tiene armas iniciales para usar como base.");
            return;
        }

        // El arma original de la plantilla (si ya se uso la herramienta antes, buscamos la original)
        string rutaBase = AssetDatabase.GetAssetPath(armasJugador.StartingWeapons[0].gameObject);
        if (string.IsNullOrEmpty(rutaBase) || rutaBase.StartsWith(Carpeta))
        {
            rutaBase = BuscarPrefab("Weapon_Blaster");
            if (rutaBase == null)
            {
                Error("No encontré el arma original de la plantilla (Weapon_Blaster).");
                return;
            }
        }

        if (!AssetDatabase.IsValidFolder(Carpeta)) AssetDatabase.CreateFolder("Assets", "Armas");

        WeaponController rifle = CrearArma(rutaBase, "M4_8", "Arma_M4", "M4",
            0.85f, WeaponShootType.Automatic, 0.1f, 30);
        WeaponController pistola = CrearArma(rutaBase, "M1911", "Arma_M1911", "M1911",
            0.22f, WeaponShootType.Manual, 0.25f, 8);

        if (rifle == null)
        {
            Error("No se pudo crear el M4. Revisen que el paquete Low Poly Weapons tenga el prefab M4_8.");
            return;
        }

        Undo.RecordObject(armasJugador, "Armas del jugador");
        armasJugador.StartingWeapons.Clear();
        armasJugador.StartingWeapons.Add(rifle);
        if (pistola != null) armasJugador.StartingWeapons.Add(pistola);
        PrefabUtility.RecordPrefabInstancePropertyModifications(armasJugador);
        EditorUtility.SetDirty(armasJugador);
        EditorSceneManager.MarkSceneDirty(armasJugador.gameObject.scene);

        Selection.activeObject = rifle.gameObject;
        EditorGUIUtility.PingObject(rifle.gameObject);

        EditorUtility.DisplayDialog("¡Armas listas!",
            "Se crearon Arma_M4 y Arma_M1911 en la carpeta Assets/Armas y se le pusieron al jugador.\n\n" +
            "Guarden la escena con Ctrl + S y denle Play.", "Listo");
    }

    static WeaponController CrearArma(string rutaBase, string nombreModelo, string nombreArchivo, string nombreArma,
                                      float largo, WeaponShootType tipoDisparo, float cadencia, int municion)
    {
        string rutaModelo = BuscarPrefab(nombreModelo);
        if (rutaModelo == null)
        {
            Debug.LogWarning("Crear armas: no encontré el modelo " + nombreModelo);
            return null;
        }

        string ruta = Carpeta + "/" + nombreArchivo + ".prefab";
        AssetDatabase.DeleteAsset(ruta);
        if (!AssetDatabase.CopyAsset(rutaBase, ruta))
        {
            Debug.LogWarning("Crear armas: no pude copiar el arma base.");
            return null;
        }

        GameObject raiz = PrefabUtility.LoadPrefabContents(ruta);
        try
        {
            WeaponController arma = raiz.GetComponent<WeaponController>();
            if (arma == null)
            {
                Debug.LogWarning("Crear armas: el arma base no tiene WeaponController.");
                return null;
            }

            // Esconder el modelo de ciencia ficcion
            foreach (Renderer r in raiz.GetComponentsInChildren<Renderer>(true)) r.enabled = false;

            Transform padre = arma.WeaponRoot != null ? arma.WeaponRoot.transform : raiz.transform;

            // Poner el modelo nuevo
            GameObject modeloAsset = AssetDatabase.LoadAssetAtPath<GameObject>(rutaModelo);
            GameObject modelo = (GameObject)Object.Instantiate(modeloAsset);
            modelo.name = "ModeloArma";
            foreach (Collider c in modelo.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (Rigidbody rb in modelo.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
            foreach (Animator an in modelo.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(an);

            modelo.transform.SetParent(padre, false);
            modelo.transform.localPosition = Vector3.zero;
            modelo.transform.localRotation = Quaternion.identity;

            // Acostar el arma para que su lado mas largo apunte hacia adelante (eje Z)
            Bounds medida = Medir(modelo);
            if (medida.size.x >= medida.size.y && medida.size.x >= medida.size.z)
                modelo.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
            else if (medida.size.y >= medida.size.z)
                modelo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // Escalar al largo deseado
            medida = Medir(modelo);
            if (medida.size.z > 0.0001f)
            {
                modelo.transform.localScale *= largo / medida.size.z;
            }

            // Poner la punta del arma donde estaba la boca del arma original
            medida = Medir(modelo);
            if (arma.WeaponMuzzle != null)
            {
                Vector3 frente = new Vector3(medida.center.x, medida.center.y, medida.max.z);
                modelo.transform.position += arma.WeaponMuzzle.position - frente;
            }

            // Forma de disparar
            arma.WeaponName = nombreArma;
            arma.ShootType = tipoDisparo;
            arma.DelayBetweenShots = cadencia;
            arma.MaxAmmo = municion;

            PrefabUtility.SaveAsPrefabAsset(raiz, ruta);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(raiz);
        }

        GameObject guardado = AssetDatabase.LoadAssetAtPath<GameObject>(ruta);
        return guardado != null ? guardado.GetComponent<WeaponController>() : null;
    }

    static Bounds Medir(GameObject obj)
    {
        Renderer[] partes = obj.GetComponentsInChildren<Renderer>(true);
        if (partes.Length == 0) return new Bounds(obj.transform.position, Vector3.zero);
        Bounds b = partes[0].bounds;
        foreach (Renderer r in partes) b.Encapsulate(r.bounds);
        return b;
    }

    static string BuscarPrefab(string nombre)
    {
        return AssetDatabase.FindAssets(nombre + " t:Prefab")
            .Select(AssetDatabase.GUIDToAssetPath)
            .FirstOrDefault(r => System.IO.Path.GetFileNameWithoutExtension(r) == nombre);
    }

    static void Error(string mensaje)
    {
        Debug.LogError("Crear armas: " + mensaje.Replace("\n", " "));
        EditorUtility.DisplayDialog("No se pudieron crear las armas", mensaje, "OK");
    }
}
