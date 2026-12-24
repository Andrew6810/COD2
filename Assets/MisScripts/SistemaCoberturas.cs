using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Encuentra solo los lugares del mapa donde un soldado se puede cubrir
// (al lado de muros, jardineras, columnas, toldos, letras...) y los reparte
// entre los soldados para que no se metan dos en el mismo sitio.
// Se prepara solo la primera vez que un soldado lo necesita.
public static class SistemaCoberturas
{
    public class Punto
    {
        public Vector3 pos;          // en el NavMesh
        public Vector3 haciaMuro;    // direccion hacia lo que lo tapa (horizontal)
        public bool alta;            // tapa todo el cuerpo (si no, solo hasta la cintura)
        public IASoldado ocupante;
    }

    static List<Punto> puntos;
    public static int Cantidad => puntos != null ? puntos.Count : 0;

    // Con la recarga de dominio apagada los datos estaticos sobreviven: limpiar en cada Play
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Reiniciar()
    {
        puntos = null;
    }

    static readonly Vector3[] direcciones =
    {
        new Vector3(1, 0, 0), new Vector3(-1, 0, 0), new Vector3(0, 0, 1), new Vector3(0, 0, -1),
        new Vector3(0.707f, 0, 0.707f), new Vector3(-0.707f, 0, 0.707f), new Vector3(0.707f, 0, -0.707f), new Vector3(-0.707f, 0, -0.707f)
    };

    public static void Preparar()
    {
        if (puntos != null) return;
        puntos = new List<Punto>();

        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        if (tri.vertices == null || tri.vertices.Length == 0) return;
        Bounds b = new Bounds(tri.vertices[0], Vector3.zero);
        foreach (Vector3 v in tri.vertices) b.Encapsulate(v);
        // Los soldados pelean cerca del jugador: no hace falta revisar un area gigante
        if (b.size.x > 400f || b.size.z > 400f) b = new Bounds(b.center, new Vector3(Mathf.Min(b.size.x, 400f), b.size.y, Mathf.Min(b.size.z, 400f)));

        const float paso = 1.6f;
        RaycastHit[] golpes = new RaycastHit[8];
        for (float x = b.min.x; x <= b.max.x; x += paso)
        {
            for (float z = b.min.z; z <= b.max.z; z += paso)
            {
                // Puede haber varios pisos (plaza y terraza): revisar cada superficie
                int n = Physics.RaycastNonAlloc(new Vector3(x, b.max.y + 10f, z), Vector3.down, golpes, b.size.y + 25f, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    if (golpes[i].collider.name == "ParedInvisible") continue; // encima de las paredes invisibles no
                    if (!NavMesh.SamplePosition(golpes[i].point, out NavMeshHit hit, 0.5f, NavMesh.AllAreas)) continue;
                    if (Mathf.Abs(hit.position.y - golpes[i].point.y) > 0.4f) continue;
                    ProbarPunto(hit.position);
                }
            }
        }
    }

    static void ProbarPunto(Vector3 p)
    {
        // Ya hay uno muy cerca
        foreach (Punto q in puntos)
            if ((q.pos - p).sqrMagnitude < 1.2f) return;

        float mejor = float.MaxValue;
        Vector3 dirMejor = Vector3.zero;
        bool alta = false;
        foreach (Vector3 d in direcciones)
        {
            if (!Golpea(p + Vector3.up * 0.9f, d, 1.3f, out float dist)) continue;
            if (dist < mejor)
            {
                mejor = dist;
                dirMejor = d;
                alta = Golpea(p + Vector3.up * 1.65f, d, dist + 0.4f, out _);
            }
        }
        if (dirMejor == Vector3.zero) return;
        puntos.Add(new Punto { pos = p, haciaMuro = dirMejor, alta = alta });
    }

    // Raycast que ignora soldados, el jugador y las paredes invisibles del borde
    static bool Golpea(Vector3 desde, Vector3 dir, float largo, out float distancia)
    {
        distancia = 0f;
        RaycastHit[] hs = Physics.RaycastAll(desde, dir, largo, ~0, QueryTriggerInteraction.Ignore);
        float menor = float.MaxValue;
        foreach (RaycastHit h in hs)
        {
            if (!SirveDeCobertura(h.collider)) continue;
            if (h.distance < menor) menor = h.distance;
        }
        if (menor == float.MaxValue) return false;
        distancia = menor;
        return true;
    }

    public static bool SirveDeCobertura(Collider c)
    {
        if (c == null) return false;
        if (c.name == "ParedInvisible") return false;
        if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) return false;
        if (c.GetComponentInParent<IASoldado>() != null) return false;
        if (c.GetComponentInParent<Unity.FPS.Gameplay.PlayerCharacterController>() != null) return false;
        if (c.GetComponentInParent<NavMeshAgent>() != null) return false;
        return true;
    }

    // ¿Algo tapa la linea entre el jugador y el soldado parado en este punto?
    public static bool Protege(Punto p, Vector3 ojosAmenaza)
    {
        Vector3 pecho = p.pos + Vector3.up * (p.alta ? 1.35f : 0.8f);
        Vector3 d = pecho - ojosAmenaza;
        float largo = d.magnitude;
        RaycastHit[] hs = Physics.RaycastAll(ojosAmenaza, d / largo, largo - 0.3f, ~0, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit h in hs)
        {
            if (h.collider.name == "ParedInvisible") continue;
            if (h.collider.GetComponentInParent<Unity.FPS.Gameplay.PlayerCharacterController>() != null) continue;
            if (h.collider.GetComponentInParent<IASoldado>() != null) continue;
            return true;
        }
        return false;
    }

    // Busca la mejor cobertura para un soldado.
    //  distMin/distMax: que tan lejos del jugador la quiere
    //  radio: que tan lejos de donde esta el soldado puede ir a buscar
    //  ladoPreferido: para flanquear (direccion desde el jugador); Vector3.zero = da igual
    public static Punto Buscar(IASoldado quien, Vector3 desde, Vector3 amenaza, Vector3 ojosAmenaza,
                               float distMin, float distMax, float radio, Vector3 ladoPreferido, bool preferirAltura)
    {
        Preparar();
        if (puntos == null || puntos.Count == 0) return null;

        float ideal = (distMin + distMax) * 0.5f;
        List<KeyValuePair<float, Punto>> candidatos = new List<KeyValuePair<float, Punto>>();
        foreach (Punto p in puntos)
        {
            if (p.ocupante != null && p.ocupante != quien) continue;
            float d = Vector3.Distance(desde, p.pos);
            if (d > radio) continue;
            float dj = Vector3.Distance(new Vector3(p.pos.x, 0, p.pos.z), new Vector3(amenaza.x, 0, amenaza.z));
            if (dj < distMin * 0.7f || dj > distMax * 1.3f) continue;

            // Lo que tapa tiene que quedar entre el punto y el jugador
            Vector3 haciaAmenaza = amenaza - p.pos; haciaAmenaza.y = 0f; haciaAmenaza.Normalize();
            float tapa = Vector3.Dot(haciaAmenaza, p.haciaMuro);
            if (tapa < 0.35f) continue;

            float puntaje = d * 0.8f + Mathf.Abs(dj - ideal) * 0.7f - (p.alta ? 3f : 0f) - tapa * 2f;
            if (preferirAltura) puntaje -= Mathf.Clamp(p.pos.y - amenaza.y, -2f, 4f) * 1.5f;
            if (ladoPreferido != Vector3.zero)
            {
                Vector3 desdeAmenaza = p.pos - amenaza; desdeAmenaza.y = 0f;
                puntaje += (1f - Vector3.Dot(desdeAmenaza.normalized, ladoPreferido)) * 5f;
            }
            // No amontonarse
            foreach (Punto q in puntos)
                if (q.ocupante != null && q.ocupante != quien && (q.pos - p.pos).sqrMagnitude < 9f) puntaje += 4f;

            candidatos.Add(new KeyValuePair<float, Punto>(puntaje, p));
        }
        candidatos.Sort((a, b) => a.Key.CompareTo(b.Key));

        // Revisar de verdad (con rayos) solo los mejores
        int revisados = 0;
        foreach (KeyValuePair<float, Punto> c in candidatos)
        {
            if (revisados++ > 14) break;
            if (Protege(c.Value, ojosAmenaza)) return c.Value;
        }
        return null;
    }

    public static void Ocupar(Punto p, IASoldado quien)
    {
        if (p != null) p.ocupante = quien;
    }

    public static void Liberar(Punto p, IASoldado quien)
    {
        if (p != null && p.ocupante == quien) p.ocupante = null;
    }
}
