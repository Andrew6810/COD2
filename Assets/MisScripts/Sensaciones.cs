using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

// Que cada disparo se sienta brutal:
//  - Sacudon de camara (al disparar, al recibir dano, golpes del jefe, explosiones)
//  - Numeros de dano que saltan donde pego la bala (amarillos en la cabeza)
//  - Sonidos de impacto: "tic" al pegar, "ding" en la cabeza, golpe seco al matar
//  - "¡A LA CABEZA!" al matar de un tiro en la cabeza
//  - Camara lenta al matar al jefe y en la ultima baja de cada ronda
// La agrega sola el GestorRondas.
public class Sensaciones : MonoBehaviour
{
    public static Sensaciones Instancia { get; private set; }

    [Range(0f, 2f)] public float fuerzaSacudon = 1f;
    [Range(0f, 1f)] public float volumen = 0.7f;

    PlayerCharacterController jugador;
    PlayerWeaponsManager armas;
    WeaponController armaSuscrita;
    Camera cam;
    AudioSource fuente;
    AudioClip sGolpe, sCabeza, sMuerte;

    // Ultimo impacto del jugador en cada enemigo
    struct Impacto { public Vector3 punto; public bool cabeza; public float tiempo; }
    readonly Dictionary<Health, Impacto> impactos = new Dictionary<Health, Impacto>();

    // Sacudon
    float sacudon;
    float semilla;

    // Numeros de dano
    class Numero { public TextMeshProUGUI t; public Vector3 mundo; public float inicio, valor; public Health de; public bool cabeza; }
    readonly List<Numero> numeros = new List<Numero>();
    RectTransform lienzo;
    TextMeshProUGUI textoCabeza;
    float finTextoCabeza;

    // Camara lenta
    Coroutine lenta;

    void Awake()
    {
        Instancia = this;
        semilla = Random.value * 100f;
    }

    void OnDestroy()
    {
        ProjectileStandard.AlImpactar -= AlImpactar;
        if (armaSuscrita != null) armaSuscrita.OnShoot -= AlDisparar;
        if (Instancia == this) Instancia = null;
        if (lenta != null) { Time.timeScale = 1f; Time.fixedDeltaTime = 0.02f; }
    }

    void Start()
    {
        jugador = FindAnyObjectByType<PlayerCharacterController>();
        if (jugador != null)
        {
            armas = jugador.GetComponent<PlayerWeaponsManager>();
            cam = jugador.PlayerCamera;
            Health h = jugador.GetComponent<Health>();
            if (h != null) h.OnDamaged += (dano, f) =>
            {
                Sacudir(Mathf.Clamp(dano / 25f, 0.25f, 1f) * 0.9f);
                Estadisticas.JugadorHerido(dano);
            };
        }
        ProjectileStandard.AlImpactar += AlImpactar;

        fuente = gameObject.AddComponent<AudioSource>();
        fuente.playOnAwake = false;
        fuente.spatialBlend = 0f;
        sGolpe = CrearSonido("Golpe", 0.05f, (t, i) => (Random.value * 2f - 1f) * Mathf.Exp(-t * 90f) * 0.6f + Mathf.Sin(t * 2f * Mathf.PI * 1900f) * Mathf.Exp(-t * 120f) * 0.4f);
        sCabeza = CrearSonido("Cabeza", 0.22f, (t, i) => (Mathf.Sin(t * 2f * Mathf.PI * 1750f) * 0.6f + Mathf.Sin(t * 2f * Mathf.PI * 2630f) * 0.35f) * Mathf.Exp(-t * 18f));
        sMuerte = CrearSonido("Muerte", 0.16f, (t, i) => (Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(160f, 60f, t / 0.16f)) * 0.9f + (Random.value * 2f - 1f) * 0.25f) * Mathf.Exp(-t * 22f));

        CrearLienzo();
    }


    // ---------------------------------------------------------------
    // Lo que llaman otros scripts
    // ---------------------------------------------------------------

    public static void Sacudir(float fuerza)
    {
        if (Instancia != null) Instancia.sacudon = Mathf.Min(1.5f, Mathf.Max(Instancia.sacudon, fuerza));
    }

    public static void CamaraLenta(float escala, float segundosReales)
    {
        if (Instancia == null || Time.timeScale < 0.99f) return; // no meterse con la pausa de la tienda o las mejoras
        if (Instancia.lenta != null) Instancia.StopCoroutine(Instancia.lenta);
        Instancia.lenta = Instancia.StartCoroutine(Instancia.Lenta(escala, segundosReales));
    }

    // ¿El ultimo tiro que recibio este enemigo fue en la cabeza?
    public bool UltimoFueCabeza(Health h)
    {
        return h != null && impactos.TryGetValue(h, out Impacto i) && i.cabeza && Time.time - i.tiempo < 0.5f;
    }

    // El GestorRondas avisa cuando el jugador le hace dano a un enemigo
    public void AlDanarEnemigo(Health h, float dano)
    {
        Estadisticas.DanoHecho += dano;
        Vector3 punto = h.transform.position + Vector3.up * 1.5f;
        bool cabeza = false;
        if (impactos.TryGetValue(h, out Impacto i) && Time.time - i.tiempo < 0.15f)
        {
            punto = i.punto;
            cabeza = i.cabeza;
        }
        MostrarNumero(h, punto, dano, cabeza);
    }

    public void AlMatar(Health h, bool esJefe, bool ultimaDeRonda)
    {
        bool cabeza = UltimoFueCabeza(h);
        Sonar(sMuerte, 0.9f);
        if (cabeza)
        {
            textoCabeza.text = "¡A LA CABEZA!";
            finTextoCabeza = Time.unscaledTime + 1.1f;
        }
        if (esJefe) CamaraLenta(0.2f, 1.6f);
        else if (ultimaDeRonda) CamaraLenta(0.35f, 0.7f);
        impactos.Remove(h);
    }

    // ---------------------------------------------------------------

    void AlImpactar(ProjectileStandard bala, Vector3 punto, Collider col)
    {
        if (bala == null || jugador == null || bala.Dueno == null) return;
        if (bala.Dueno != jugador.gameObject && !bala.Dueno.transform.IsChildOf(jugador.transform)) return;

        Damageable d = col != null ? col.GetComponent<Damageable>() : null;
        if (d == null || d.Health == null || d.Health.gameObject == jugador.gameObject) return;
        if (d.Health.CurrentHealth <= 0f) return;

        bool cabeza = ZonasDano.EsCabeza(col);
        impactos[d.Health] = new Impacto { punto = punto, cabeza = cabeza, tiempo = Time.time };
        Estadisticas.Impactos++;
        if (cabeza) Estadisticas.ImpactosCabeza++;
        Sonar(cabeza ? sCabeza : sGolpe, cabeza ? 0.8f : 0.5f);
    }

    void AlDisparar()
    {
        if (armaSuscrita != null) Estadisticas.Disparos += Mathf.Max(1, armaSuscrita.BulletsPerShot);
        Sacudir(0.12f);
    }

    void Update()
    {
        // Seguir el arma que el jugador tiene en la mano (para contar disparos)
        WeaponController activa = armas != null ? armas.GetActiveWeapon() : null;
        if (activa != armaSuscrita)
        {
            if (armaSuscrita != null) armaSuscrita.OnShoot -= AlDisparar;
            armaSuscrita = activa;
            if (armaSuscrita != null) armaSuscrita.OnShoot += AlDisparar;
        }

        ActualizarNumeros();
        float tc = finTextoCabeza - Time.unscaledTime;
        textoCabeza.alpha = Mathf.Clamp01(tc / 0.3f);
        textoCabeza.transform.localScale = Vector3.one * (1f + Mathf.Clamp01((tc - 0.8f) / 0.3f) * 0.4f);
    }

    void LateUpdate()
    {
        if (cam == null || sacudon <= 0.001f) return;
        float t = Time.unscaledTime * 28f;
        float f = sacudon * sacudon * 2.2f * fuerzaSacudon;
        Vector3 giro = new Vector3(
            (Mathf.PerlinNoise(semilla, t) - 0.5f) * 2f * f,
            (Mathf.PerlinNoise(semilla + 10f, t) - 0.5f) * 2f * f,
            (Mathf.PerlinNoise(semilla + 20f, t) - 0.5f) * 1.2f * f);
        // La plantilla vuelve a poner la rotacion de la camara cada cuadro, asi que esto no se acumula
        cam.transform.localRotation = cam.transform.localRotation * Quaternion.Euler(giro);
        sacudon = Mathf.MoveTowards(sacudon, 0f, Time.unscaledDeltaTime * 2.8f);
    }

    IEnumerator Lenta(float escala, float duracion)
    {
        Time.timeScale = escala;
        Time.fixedDeltaTime = 0.02f * escala;
        yield return new WaitForSecondsRealtime(duracion);
        // Volver de a poquito
        float t = 0f;
        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / 0.25f;
            if (Time.timeScale < 0.01f) break; // alguien pauso: no tocar
            Time.timeScale = Mathf.Lerp(escala, 1f, t);
            Time.fixedDeltaTime = 0.02f * Time.timeScale;
            yield return null;
        }
        if (Time.timeScale >= 0.01f) Time.timeScale = 1f;
        Time.fixedDeltaTime = 0.02f;
        lenta = null;
    }

    // ---------------------------------------------------------------
    // Numeros de dano
    // ---------------------------------------------------------------

    void CrearLienzo()
    {
        GameObject c = new GameObject("HUD_Numeros", typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = c.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 48;
        CanvasScaler cs = c.GetComponent<CanvasScaler>();
        cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        cs.referenceResolution = new Vector2(1920, 1080);
        cs.matchWidthOrHeight = 0.5f;
        lienzo = c.GetComponent<RectTransform>();

        textoCabeza = Texto("TextoCabeza", 30, new Color(1f, 0.82f, 0.2f));
        textoCabeza.rectTransform.anchoredPosition = new Vector2(0f, 70f);
        textoCabeza.alpha = 0f;
    }

    TextMeshProUGUI Texto(string nombre, float tam, Color color)
    {
        GameObject o = new GameObject(nombre, typeof(RectTransform));
        o.transform.SetParent(lienzo, false);
        RectTransform rt = o.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(400, 60);
        TextMeshProUGUI t = o.AddComponent<TextMeshProUGUI>();
        t.fontSize = tam;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.color = color;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.outlineWidth = 0.2f;
        t.outlineColor = new Color32(0, 0, 0, 220);
        return t;
    }

    void MostrarNumero(Health h, Vector3 punto, float dano, bool cabeza)
    {
        // Varios perdigones seguidos al mismo enemigo: sumar en el mismo numero
        foreach (Numero n in numeros)
        {
            if (n.de == h && Time.time - n.inicio < 0.25f)
            {
                n.valor += dano;
                n.cabeza |= cabeza;
                n.inicio = Time.time;
                Pintar(n);
                return;
            }
        }
        Numero nuevo;
        if (numeros.Count >= 24) { nuevo = numeros[0]; numeros.RemoveAt(0); }
        else nuevo = new Numero { t = Texto("Numero", 26, Color.white) };
        nuevo.de = h;
        nuevo.mundo = punto + Random.insideUnitSphere * 0.15f;
        nuevo.inicio = Time.time;
        nuevo.valor = dano;
        nuevo.cabeza = cabeza;
        Pintar(nuevo);
        numeros.Add(nuevo);
    }

    void Pintar(Numero n)
    {
        n.t.text = Mathf.CeilToInt(n.valor).ToString();
        n.t.color = n.cabeza ? new Color(1f, 0.82f, 0.2f) : Color.white;
        n.t.fontSize = n.cabeza ? 32 : 24;
    }

    void ActualizarNumeros()
    {
        if (cam == null) return;
        for (int i = numeros.Count - 1; i >= 0; i--)
        {
            Numero n = numeros[i];
            float edad = (Time.time - n.inicio) / 0.8f;
            if (edad >= 1f)
            {
                n.t.alpha = 0f;
                Destroy(n.t.gameObject);
                numeros.RemoveAt(i);
                continue;
            }
            Vector3 pantalla = cam.WorldToScreenPoint(n.mundo);
            if (pantalla.z < 0f) { n.t.alpha = 0f; continue; }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(lienzo, pantalla, null, out Vector2 local);
            n.t.rectTransform.anchoredPosition = local + Vector2.up * (edad * 60f);
            n.t.alpha = edad < 0.6f ? 1f : 1f - (edad - 0.6f) / 0.4f;
            float pop = edad < 0.1f ? 1f + (0.1f - edad) * 4f : 1f;
            n.t.transform.localScale = Vector3.one * pop;
        }
    }

    // ---------------------------------------------------------------
    // Sonidos hechos por codigo
    // ---------------------------------------------------------------

    delegate float Onda(float t, int i);

    static AudioClip CrearSonido(string nombre, float duracion, Onda onda)
    {
        const int hz = 44100;
        int n = Mathf.CeilToInt(duracion * hz);
        float[] datos = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)hz;
            float fin = Mathf.Clamp01((duracion - t) / 0.01f); // sin clic al final
            datos[i] = Mathf.Clamp(onda(t, i), -1f, 1f) * fin;
        }
        AudioClip c = AudioClip.Create(nombre, n, 1, hz, false);
        c.SetData(datos, 0);
        return c;
    }

    void Sonar(AudioClip c, float vol)
    {
        if (fuente != null && c != null) fuente.PlayOneShot(c, vol * volumen);
    }
}
