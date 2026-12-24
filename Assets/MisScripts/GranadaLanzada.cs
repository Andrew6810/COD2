using System.Collections.Generic;
using UnityEngine;
using Unity.FPS.Game;

public enum TipoGranada { Granada, Tote, Molotov }

// Lo que el jugador lanza con la G:
//  - GRANADA: explota a los 2 segundos, mucho dano en area.
//  - TOTE: petardo con mecha que suelta chispas; los soldados cercanos se distraen
//    mirandolo y al reventar aturde a los que esten cerca.
//  - MOLOTOV: botella de aguardiente que se rompe al caer y deja fuego unos segundos.
// Lo crea el script Granadas.
public class GranadaLanzada : MonoBehaviour
{
    public TipoGranada tipo;
    public GameObject lanzador;
    public GameObject vfxExplosion;
    public AudioClip sonidoExplosion;
    [Tooltip("Segundos de mecha que le quedan (si se cocino en la mano). -1 = la normal")]
    public float mecha = -1f;

    float inicio;
    bool termino;

    // Granadas que estan en el piso ahora (para poder devolverlas)
    public static readonly System.Collections.Generic.List<GranadaLanzada> Activas = new System.Collections.Generic.List<GranadaLanzada>();
    public bool Termino => termino;
    public float MechaRestante => (mecha >= 0f ? mecha : (tipo == TipoGranada.Tote ? 2.5f : 2.2f)) - (Time.time - inicio);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void LimpiarLista() { Activas.Clear(); }

    void Awake() { inicio = Time.time; }
    void OnEnable() { if (!Activas.Contains(this)) Activas.Add(this); }
    void OnDisable() { Activas.Remove(this); }
    Light luz;
    Rigidbody rb;

    static Texture2D texturaSuave;
    static Material matParticulas;

    void Start()
    {
        inicio = Time.time;
        rb = GetComponent<Rigidbody>();
        if (tipo == TipoGranada.Tote)
        {
            Chispas(transform, 45f, new Color(1f, 0.85f, 0.3f), 0.05f, 0.35f);
            luz = gameObject.AddComponent<Light>();
            luz.type = LightType.Point;
            luz.color = new Color(1f, 0.7f, 0.3f);
            luz.range = 3f;
            // Distraer a los soldados que esten cerca
            foreach (IASoldado ia in FindObjectsByType<IASoldado>())
                if (Vector3.Distance(ia.transform.position, transform.position) < 18f) ia.Distraer(transform.position, 3.2f);
        }
        else if (tipo == TipoGranada.Molotov)
        {
            Chispas(transform, 25f, new Color(1f, 0.55f, 0.15f), 0.1f, 0.25f);
        }
    }

    void Update()
    {
        if (termino) return;
        float edad = Time.time - inicio;
        if (luz != null) luz.intensity = 1.5f + Mathf.PerlinNoise(Time.time * 20f, 0f) * 2f;

        switch (tipo)
        {
            case TipoGranada.Granada:
                if (edad >= (mecha >= 0f ? mecha : 2.2f)) Explotar();
                break;
            case TipoGranada.Tote:
                // Que los soldados lo sigan mirando mientras suena la mecha
                if (edad >= (mecha >= 0f ? mecha : 2.5f)) Reventar();
                break;
            case TipoGranada.Molotov:
                if (edad >= 4f) Romper(transform.position);
                break;
        }
    }

    void OnCollisionEnter(Collision c)
    {
        if (termino || tipo != TipoGranada.Molotov) return;
        if (c.relativeVelocity.magnitude > 2f || Time.time - inicio > 0.4f) Romper(c.GetContact(0).point);
    }

    // ---------------------------------------------------------------

    void Explotar()
    {
        termino = true;
        Vector3 p = transform.position;
        if (vfxExplosion != null) Destroy(Instantiate(vfxExplosion, p, Quaternion.identity), 5f);
        else Destello(p, new Color(1f, 0.6f, 0.2f), 12f, 0.4f);
        if (sonidoExplosion != null) AudioSource.PlayClipAtPoint(sonidoExplosion, p, 1f);
        HUDCriollo.ForzarArma("GRANADA", 0.3f);
        DanoEnArea(p, 6.5f, 170f, 0.12f);
        SacudirSegunDistancia(p, 1.3f, 16f);
        foreach (Collider c in Physics.OverlapSphere(p, 6f))
            if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic && c.attachedRigidbody != rb)
                c.attachedRigidbody.AddExplosionForce(600f, p, 6f, 1f);
        Destroy(gameObject);
    }

    void Reventar()
    {
        termino = true;
        Vector3 p = transform.position;
        Destello(p, new Color(1f, 0.95f, 0.8f), 9f, 0.15f);
        AudioSource.PlayClipAtPoint(SonidoTote(), p, 1f);
        HUDCriollo.ForzarArma("TOTE", 0.3f);
        DanoEnArea(p, 3f, 30f, 0.5f);
        foreach (IASoldado ia in FindObjectsByType<IASoldado>())
            if (Vector3.Distance(ia.transform.position, p) < 5.5f) ia.Aturdir(1.8f);
        SacudirSegunDistancia(p, 0.6f, 10f);
        Destroy(gameObject);
    }

    void Romper(Vector3 punto)
    {
        termino = true;
        // Buscar el piso debajo
        if (Physics.Raycast(punto + Vector3.up * 0.5f, Vector3.down, out RaycastHit piso, 4f, ~0, QueryTriggerInteraction.Ignore)) punto = piso.point;
        AudioSource.PlayClipAtPoint(SonidoVidrio(), punto, 1f);

        GameObject fuego = new GameObject("FuegoMolotov");
        fuego.transform.position = punto;
        fuego.AddComponent<FuegoArea>().Iniciar(lanzador, 3.5f, 7f, 32f);
        Destroy(gameObject);
    }

    // ---------------------------------------------------------------

    void DanoEnArea(Vector3 centro, float radio, float danoMax, float minimo)
    {
        HashSet<Health> hechos = new HashSet<Health>();
        foreach (Collider c in Physics.OverlapSphere(centro, radio, ~0, QueryTriggerInteraction.Collide))
        {
            Damageable d = c.GetComponent<Damageable>();
            if (d == null || d.Health == null || ZonasDano.EsCabeza(c) || !hechos.Add(d.Health)) continue;
            Vector3 objetivo = c.bounds.center;
            float dist = Vector3.Distance(centro, objetivo);
            if (!HayVista(centro + Vector3.up * 0.3f, objetivo, d.Health.transform)) continue;
            float dano = Mathf.Lerp(danoMax, danoMax * minimo, Mathf.Clamp01(dist / radio));
            d.InflictDamage(dano, true, lanzador);
        }
    }

    static bool HayVista(Vector3 desde, Vector3 hasta, Transform objetivo)
    {
        Vector3 dir = hasta - desde;
        foreach (RaycastHit h in Physics.RaycastAll(desde, dir.normalized, dir.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(objetivo) || h.collider.name == "ParedInvisible") continue;
            if (h.collider.GetComponent<GranadaLanzada>() != null) continue;
            return false;
        }
        return true;
    }

    void SacudirSegunDistancia(Vector3 p, float fuerza, float alcance)
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        float d = Vector3.Distance(cam.transform.position, p);
        if (d < alcance) Sensaciones.Sacudir(fuerza * (1f - d / alcance));
    }

    static void Destello(Vector3 p, Color color, float rango, float duracion)
    {
        GameObject g = new GameObject("Destello");
        g.transform.position = p + Vector3.up * 0.3f;
        Light l = g.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.range = rango;
        l.intensity = 6f;
        Destroy(g, duracion);
    }

    // ---------------------------------------------------------------
    // Particulas sencillas hechas por codigo
    // ---------------------------------------------------------------

    public static Material MaterialParticulas()
    {
        if (matParticulas != null) return matParticulas;
        if (texturaSuave == null)
        {
            const int n = 32;
            texturaSuave = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    texturaSuave.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d)));
                }
            texturaSuave.Apply();
        }
        matParticulas = new Material(Shader.Find("Sprites/Default")) { mainTexture = texturaSuave };
        return matParticulas;
    }

    public static ParticleSystem Chispas(Transform padre, float porSegundo, Color color, float tam, float vida)
    {
        GameObject g = new GameObject("Chispas");
        g.transform.SetParent(padre, false);
        ParticleSystem ps = g.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(vida * 0.6f, vida);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 3f);
        main.startSize = new ParticleSystem.MinMaxCurve(tam * 0.6f, tam);
        main.startColor = color;
        main.gravityModifier = 0.6f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 200;
        var em = ps.emission;
        em.rateOverTime = porSegundo;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = 0.02f;
        g.GetComponent<ParticleSystemRenderer>().sharedMaterial = MaterialParticulas();
        ps.Play();
        return ps;
    }

    // ---------------------------------------------------------------
    // Sonidos hechos por codigo
    // ---------------------------------------------------------------

    static AudioClip sTote, sVidrio;

    static AudioClip SonidoTote()
    {
        if (sTote != null) return sTote;
        sTote = Crear("Tote", 0.5f, t => (Random.value * 2f - 1f) * Mathf.Exp(-t * 14f) * 0.95f + Mathf.Sin(t * 2f * Mathf.PI * 70f) * Mathf.Exp(-t * 10f) * 0.5f);
        return sTote;
    }

    static AudioClip SonidoVidrio()
    {
        if (sVidrio != null) return sVidrio;
        sVidrio = Crear("Vidrio", 0.4f, t => ((Random.value * 2f - 1f) * 0.6f + Mathf.Sin(t * 2f * Mathf.PI * (3200f + Random.value * 900f)) * 0.4f) * Mathf.Exp(-t * 12f));
        return sVidrio;
    }

    delegate float Onda(float t);

    static AudioClip Crear(string nombre, float duracion, Onda onda)
    {
        const int hz = 44100;
        int n = Mathf.CeilToInt(duracion * hz);
        float[] d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)hz;
            d[i] = Mathf.Clamp(onda(t), -1f, 1f) * Mathf.Clamp01((duracion - t) / 0.01f);
        }
        AudioClip c = AudioClip.Create(nombre, n, 1, hz, false);
        c.SetData(d, 0);
        return c;
    }
}
