using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// Herramientas > Rampas en escaleras
// Pone una rampa INVISIBLE (solo colision) sobre los escalones para que el jugador no se trabe.
// Las escaleras se ven igual. Se puede usar varias veces: cambia las rampas viejas por nuevas.
public static partial class CreadorMonserrate
{
    const string NombreRampa = "RampaInvisible";

    [MenuItem("Herramientas/Rampas en escaleras")]
    static void MenuRampas()
    {
        GameObject mapa = GameObject.Find("MAPA_MONSERRATE");
        if (mapa == null || EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Rampas en escaleras", "Abran la escena Monserrate y quiten el Play.", "OK");
            return;
        }
        int n = PonerRampas(mapa.transform);
        EditorSceneManager.MarkSceneDirty(mapa.scene);
        EditorSceneManager.SaveScene(mapa.scene);
        EditorUtility.DisplayDialog("Rampas en escaleras", "¡Listo! Rampas puestas: " + n + ". Denle Play para probar.", "¡Vamos!");
    }

    public static int PonerRampas(Transform mapa)
    {
        int n = 0;
        // Plaza -> iglesia: el ultimo escalon ya queda al nivel del piso de arriba
        n += RampasDe(mapa.Find("Escaleras"), "EscaleraCentral_Escalon", false);
        n += RampasDe(mapa.Find("Escaleras"), "EscaleraOeste_Escalon", false);
        // Estacion -> plaza: tres tramos; arriba falta subir un escalon mas hasta el descanso
        n += RampasDe(mapa.Find("Subida"), "Escalon", true);
        return n;
    }

    static int RampasDe(Transform grupo, string escalon, bool unoMas)
    {
        if (grupo == null) return 0;
        List<Collider> pasos = new List<Collider>();
        List<GameObject> viejas = new List<GameObject>();
        string nombre = NombreRampa + "_" + escalon;
        foreach (Transform t in grupo)
        {
            if (t.name == nombre) viejas.Add(t.gameObject);
            else if (t.name.StartsWith(escalon) && t.TryGetComponent(out Collider c)) pasos.Add(c);
        }
        foreach (GameObject v in viejas) Object.DestroyImmediate(v);

        // De abajo (sur) hacia arriba (norte); un salto grande en z separa un tramo del otro
        pasos.Sort((a, b) => a.bounds.center.z.CompareTo(b.bounds.center.z));
        int tramos = 0, desde = 0;
        for (int i = 1; i <= pasos.Count; i++)
        {
            if (i < pasos.Count && pasos[i].bounds.center.z - pasos[i - 1].bounds.center.z < 1f) continue;
            if (i - desde > 1) { Rampa(grupo, nombre, pasos[desde].bounds, pasos[i - 1].bounds, i - desde, unoMas); tramos++; }
            desde = i;
        }
        return tramos;
    }

    // La rampa toca la punta de cada escalon
    static void Rampa(Transform grupo, string nombre, Bounds primero, Bounds ultimo, int cuantos, bool unoMas)
    {
        Vector3 a = new Vector3(primero.center.x, primero.max.y, primero.min.z);
        Vector3 b = new Vector3(a.x, ultimo.max.y, ultimo.min.z);
        Vector3 paso = (b - a) / (cuantos - 1);
        a -= paso;              // empieza en el piso de abajo
        if (unoMas) b += paso;  // y termina en el de arriba

        const float grueso = 0.2f;
        GameObject go = new GameObject(nombre);
        go.transform.SetParent(grupo, false);
        go.transform.rotation = Quaternion.LookRotation(b - a);
        go.transform.position = (a + b) * 0.5f - go.transform.up * grueso * 0.5f;
        go.AddComponent<BoxCollider>().size = new Vector3(primero.size.x, grueso, (b - a).magnitude);
        // Los enemigos siguen caminando sobre los escalones: la rampa no cuenta para el NavMesh
        go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
    }
}
