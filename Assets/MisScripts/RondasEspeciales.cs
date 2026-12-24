using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
using TMPro;
using Unity.FPS.Gameplay;

public enum TipoEspecial { Ninguna, Apagon, Aguacero, Estampida }

// RONDAS ESPECIALES (a partir de la ronda 3, cada 3 rondas, sin chocar con el jefe):
//  - APAGON: se va la luz en Monserrate. Los faroles titilan y se apagan, queda de noche
//    y el jugador saca la linterna. Los costenos tambien ven menos.
//  - AGUACERO: aguacero con neblina, truenos y relampagos. Se ve poco de lejos.
//  - ESTAMPIDA: solo salen asaltantes con escopeta, mas rapidos y en mas cantidad.
// Al sobrevivir una ronda especial se gana un bono de puntos.
// Lo agrega solo el GestorRondas.
public class RondasEspeciales : MonoBehaviour
{
    public static RondasEspeciales Instancia { get; private set; }
    public static TipoEspecial Actual { get; private set; } = TipoEspecial.Ninguna;

    // Que tanto ven los costenos (lo usa IASoldado)
    public static float MultiplicadorVision =>
        Actual == TipoEspecial.Apagon ? 0.6f : Actual == TipoEspecial.Aguacero ? 0.7f : 1f;

    [Header("Cuando salen")]
    public int primeraRonda = 3;
    public int cadaCuantas = 3;
    public int bonoPuntos = 500;
    [Tooltip("Para probar: sale esta en todas las rondas")]
    public TipoEspecial forzar = TipoEspecial.Ninguna;

    [Header("Estampida")]
    public float multiplicadorEnemigosEstampida = 1.35f;
    public float multiplicadorVelocidadEstampida = 1.18f;

    readonly TipoEspecial[] orden = { TipoEspecial.Apagon, TipoEspecial.Aguacero, TipoEspecial.Estampida };
    int vecesEspecial;

    // Luz original de la escena (para devolverla igualita)
    Light sol;
    float solIntensidad;
    Color solColor;
    AmbientMode ambienteModo;
    Color ambCielo, ambEcuador, ambSuelo, ambLuz;
    float ambIntensidad, reflejos;
    bool niebla;
    Color nieblaColor;
    float nieblaDensidad;
    FogMode nieblaModo;
    Material cieloOriginal, cieloCopia;
    float cieloExposicion = 1f;
    bool guardado;
    readonly List<Light> faroles = new List<Light>();
    readonly List<float> farolesIntensidad = new List<float>();

    // Efectos
    float peso;            // 0 = normal, 1 = efecto completo
    float pesoObjetivo;
    Light linterna;
    ParticleSystem lluvia;
    AudioSource sonidoLluvia, sonidoTrueno, sonidoVarios;
    float proximoTrueno;
    float relampago;       // brillo extra del relampago (0..1)
    Coroutine apagarFaroles;

    // Letreros
    TextMeshProUGUI titulo, subtitulo, etiqueta;
    CanvasGroup grupoTitulo;
    float finTitulo;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reiniciar() { Actual = TipoEspecial.Ninguna; }

    void Awake()
    {
        Instancia = this;
        Actual = TipoEspecial.Ninguna;
    }

    void OnDestroy()
    {
        Restaurar();
        if (Instancia == this) Instancia = null;
        Actual = TipoEspecial.Ninguna;
    }

    void Start()
    {
        CrearLetreros();
        sonidoVarios = gameObject.AddComponent<AudioSource>();
        sonidoVarios.playOnAwake = false;
        sonidoVarios.spatialBlend = 0f;
    }

    // ---------------------------------------------------------------
    // Lo llama el GestorRondas
    // ---------------------------------------------------------------

    // Al empezar cada ronda. Devuelve por cuanto multiplicar la cantidad de enemigos.
    public float EmpezarRonda(int ronda, bool rondaDeJefe)
    {
        TipoEspecial tipo = TipoEspecial.Ninguna;
        if (forzar != TipoEspecial.Ninguna) tipo = forzar;   // para probar: sale aunque sea ronda de jefe
        else if (!rondaDeJefe && ronda >= primeraRonda && (ronda - primeraRonda) % Mathf.Max(1, cadaCuantas) == 0)
        {
            // Las tres primeras en orden, despues al azar (sin repetir la anterior)
            if (vecesEspecial < orden.Length) tipo = orden[vecesEspecial];
            else
            {
                TipoEspecial anterior = orden[(vecesEspecial - 1) % orden.Length];
                do tipo = orden[Random.Range(0, orden.Length)]; while (tipo == anterior);
            }
            vecesEspecial++;
        }
        Actual = tipo;
        if (tipo == TipoEspecial.Ninguna) { etiqueta.text = ""; return 1f; }

        GuardarLuz();
        pesoObjetivo = 1f;
        switch (tipo)
        {
            case TipoEspecial.Apagon:
                MostrarTitulo("RONDA ESPECIAL", "APAGON", "Se fue la luz. Solo machete [clic/V] y granadas [G]. Vienen a machete.");
                if (BrazosProcedurales.Instancia != null) BrazosProcedurales.Instancia.ModoSinArmas(true);
                etiqueta.text = "APAGON";
                CrearLinterna();
                if (apagarFaroles != null) StopCoroutine(apagarFaroles);
                apagarFaroles = StartCoroutine(TitilarYApagar());
                sonidoVarios.PlayOneShot(SonidoApagon(), 0.9f);
                break;
            case TipoEspecial.Aguacero:
                MostrarTitulo("RONDA ESPECIAL", "AGUACERO", "Se vino el agua. De lejos no se ve nada.");
                etiqueta.text = "AGUACERO";
                CrearLluvia();
                proximoTrueno = Time.time + Random.Range(3f, 6f);
                break;
            case TipoEspecial.Estampida:
                MostrarTitulo("RONDA ESPECIAL", "ESTAMPIDA", "Solo vienen asaltantes con escopeta. No los dejes acercarse.");
                etiqueta.text = "ESTAMPIDA";
                return multiplicadorEnemigosEstampida;
        }
        return 1f;
    }

    // Al terminar la ronda (antes del descanso)
    public void TerminarRonda()
    {
        if (Actual == TipoEspecial.Ninguna) return;
        string nombre = Actual == TipoEspecial.Apagon ? "EL APAGON" : Actual == TipoEspecial.Aguacero ? "EL AGUACERO" : "LA ESTAMPIDA";
        Puntos.Agregar(bonoPuntos);
        MostrarTitulo("SOBREVIVISTE A " + nombre, "+" + bonoPuntos, "Bono por ronda especial");
        if (Actual == TipoEspecial.Apagon)
        {
            StartCoroutine(VolverLaLuz());
            if (BrazosProcedurales.Instancia != null) BrazosProcedurales.Instancia.ModoSinArmas(false);
        }
        Actual = TipoEspecial.Ninguna;
        etiqueta.text = "";
        pesoObjetivo = 0f;
    }

    // Lo llama el GestorRondas con cada enemigo que sale
    public static void AjustarEnemigo(GameObject enemigo)
    {
        // Apagon: todos sacan machete
        if (Actual == TipoEspecial.Apagon && Instancia != null)
        {
            if (enemigo.GetComponent<IAMachetero>() == null) enemigo.AddComponent<IAMachetero>();
            LanzaGranadasEnemigo lg = enemigo.GetComponent<LanzaGranadasEnemigo>();
            if (lg != null) Destroy(lg);
            return;
        }
        if (Actual != TipoEspecial.Estampida || Instancia == null) return;
        IASoldado ia = enemigo.GetComponent<IASoldado>();
        if (ia == null) return;
        ia.velocidadCorrer *= Instancia.multiplicadorVelocidadEstampida;
        ia.velocidadCaminar *= Instancia.multiplicadorVelocidadEstampida;
    }

    // ---------------------------------------------------------------
    // Luz de la escena
    // ---------------------------------------------------------------

    void GuardarLuz()
    {
        if (guardado) return;
        guardado = true;
        sol = RenderSettings.sun;
        if (sol == null)
            foreach (Light l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional && (sol == null || l.intensity > sol.intensity)) sol = l;
        if (sol != null) { solIntensidad = sol.intensity; solColor = sol.color; }
        ambienteModo = RenderSettings.ambientMode;
        ambCielo = RenderSettings.ambientSkyColor;
        ambEcuador = RenderSettings.ambientEquatorColor;
        ambSuelo = RenderSettings.ambientGroundColor;
        ambLuz = RenderSettings.ambientLight;
        ambIntensidad = RenderSettings.ambientIntensity;
        reflejos = RenderSettings.reflectionIntensity;
        niebla = RenderSettings.fog;
        nieblaColor = RenderSettings.fogColor;
        nieblaDensidad = RenderSettings.fogDensity;
        nieblaModo = RenderSettings.fogMode;
        cieloOriginal = RenderSettings.skybox;
        if (cieloOriginal != null)
        {
            // Se trabaja sobre una copia para no danar el material del proyecto
            cieloCopia = new Material(cieloOriginal);
            if (cieloCopia.HasProperty("_Exposure")) cieloExposicion = cieloCopia.GetFloat("_Exposure");
            RenderSettings.skybox = cieloCopia;
        }
        faroles.Clear();
        farolesIntensidad.Clear();
        foreach (Light l in FindObjectsByType<Light>())
        {
            if (l.type != LightType.Point || l == linterna) continue;
            if (l.GetComponentInParent<Unity.FPS.Game.Health>() != null) continue;   // no las de los personajes
            if (l.name == "Luz")
            {
                faroles.Add(l);
                farolesIntensidad.Add(l.intensity);
            }
        }
    }

    void Restaurar()
    {
        if (!guardado) return;
        if (sol != null) { sol.intensity = solIntensidad; sol.color = solColor; }
        RenderSettings.ambientMode = ambienteModo;
        RenderSettings.ambientSkyColor = ambCielo;
        RenderSettings.ambientEquatorColor = ambEcuador;
        RenderSettings.ambientGroundColor = ambSuelo;
        RenderSettings.ambientLight = ambLuz;
        RenderSettings.ambientIntensity = ambIntensidad;
        RenderSettings.reflectionIntensity = reflejos;
        RenderSettings.fog = niebla;
        RenderSettings.fogColor = nieblaColor;
        RenderSettings.fogDensity = nieblaDensidad;
        RenderSettings.fogMode = nieblaModo;
        if (cieloOriginal != null) RenderSettings.skybox = cieloOriginal;
        if (cieloCopia != null) Destroy(cieloCopia);
        cieloCopia = null;
        for (int i = 0; i < faroles.Count; i++) if (faroles[i] != null) faroles[i].intensity = farolesIntensidad[i];
        guardado = false;
    }

    void Update()
    {
        peso = Mathf.MoveTowards(peso, pesoObjetivo, Time.deltaTime / 2.5f);
        // Si al empezar el apagon estaba lanzando algo, guardar el arma apenas termine
        if (Actual == TipoEspecial.Apagon && BrazosProcedurales.Instancia != null && !BrazosProcedurales.Instancia.SinArmas)
            BrazosProcedurales.Instancia.ModoSinArmas(true);
        float k = peso * peso * (3f - 2f * peso);

        // Que tan oscuro y que niebla segun el efecto que este (o se este yendo)
        bool apagon = linterna != null && (Actual == TipoEspecial.Apagon || pesoObjetivo == 0f && linterna.enabled);
        bool agua = lluvia != null && (Actual == TipoEspecial.Aguacero || pesoObjetivo == 0f && lluvia.isEmitting);

        if (guardado)
        {
            float luz = 1f, ambiente = 1f, exposicion = 1f, densidad = nieblaDensidad;
            Color colorNiebla = nieblaColor, colorSol = solColor;
            if (apagon)
            {
                luz = Mathf.Lerp(1f, 0.03f, k);
                ambiente = Mathf.Lerp(1f, 0.12f, k);
                exposicion = Mathf.Lerp(1f, 0.12f, k);
                densidad = Mathf.Lerp(nieblaDensidad, 0.018f, k);
                colorNiebla = Color.Lerp(nieblaColor, new Color(0.02f, 0.03f, 0.06f), k);
                colorSol = Color.Lerp(solColor, new Color(0.5f, 0.6f, 1f), k);
            }
            else if (agua)
            {
                float rel = relampago;
                luz = Mathf.Lerp(1f, 0.35f, k) + rel * 2.5f;
                ambiente = Mathf.Lerp(1f, 0.5f, k) + rel * 1.5f;
                exposicion = Mathf.Lerp(1f, 0.45f, k) + rel;
                densidad = Mathf.Lerp(nieblaDensidad, 0.028f, k);
                colorNiebla = Color.Lerp(nieblaColor, new Color(0.42f, 0.45f, 0.5f), k);
                colorSol = Color.Lerp(solColor, new Color(0.75f, 0.8f, 0.9f), k);
            }

            if (sol != null) { sol.intensity = solIntensidad * luz; sol.color = colorSol; }
            RenderSettings.ambientSkyColor = ambCielo * ambiente;
            RenderSettings.ambientEquatorColor = ambEcuador * ambiente;
            RenderSettings.ambientGroundColor = ambSuelo * ambiente;
            RenderSettings.ambientLight = ambLuz * ambiente;
            RenderSettings.ambientIntensity = ambIntensidad * ambiente;
            RenderSettings.reflectionIntensity = reflejos * ambiente;
            RenderSettings.fog = niebla || apagon || agua;
            if (!niebla && (apagon || agua)) RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = colorNiebla;
            RenderSettings.fogDensity = densidad;
            if (cieloCopia != null && cieloCopia.HasProperty("_Exposure")) cieloCopia.SetFloat("_Exposure", cieloExposicion * exposicion);

            // Todo volvio a la normalidad
            if (peso <= 0f && pesoObjetivo <= 0f)
            {
                Restaurar();
                if (linterna != null) linterna.enabled = false;
                if (luzArmas != null) luzArmas.enabled = false;
                if (lluvia != null) lluvia.Stop();
            }
        }

        // Linterna
        if (linterna != null && linterna.enabled)
        {
            // Un parpadeo muy leve de vez en cuando, como linterna de pilas
            float pilas = Mathf.PerlinNoise(Time.time * 3f, 7f) > 0.92f ? 0.85f : 1f;
            linterna.intensity = intensidadLinterna * k * pilas;
            if (luzArmas != null) luzArmas.intensity = 0.6f * k;
        }

        // Aguacero: sonido, relampagos y truenos
        if (sonidoLluvia != null) sonidoLluvia.volume = (agua ? 0.55f : 0f) * k;
        if (lluvia != null)
        {
            var em = lluvia.emission;
            em.rateOverTime = CantidadLluvia() * k;
        }
        if (Actual == TipoEspecial.Aguacero && Time.time >= proximoTrueno)
        {
            proximoTrueno = Time.time + Random.Range(7f, 15f);
            StartCoroutine(Trueno());
        }
        relampago = Mathf.MoveTowards(relampago, 0f, Time.deltaTime * 6f);

        // Letrero grande
        if (grupoTitulo != null)
        {
            float queda = finTitulo - Time.time;
            grupoTitulo.alpha = Mathf.Clamp01(queda / 0.6f) * Mathf.Clamp01((4.2f - queda) / 0.3f);
        }
    }

    // ---------------------------------------------------------------
    // Apagon
    // ---------------------------------------------------------------

    Light luzArmas;
    float intensidadLinterna = 28f;

    void CrearLinterna()
    {
        if (linterna == null)
        {
            PlayerCharacterController pj = FindAnyObjectByType<PlayerCharacterController>();
            if (pj == null || pj.PlayerCamera == null) return;
            PlayerWeaponsManager armas = pj.GetComponent<PlayerWeaponsManager>();
            int mascaraArma = armas != null ? armas.FpsWeaponLayer.value : 0;

            // La linterna va un poco DELANTE del arma: asi el arma no le tapa la luz
            // ni la quema de blanco. No alumbra el arma (capa del arma excluida).
            GameObject g = new GameObject("Linterna");
            g.transform.SetParent(pj.PlayerCamera.transform, false);
            g.transform.localPosition = new Vector3(0.05f, -0.05f, 0.9f);
            linterna = g.AddComponent<Light>();
            linterna.type = LightType.Spot;
            linterna.range = 45f;
            linterna.spotAngle = 58f;
            linterna.innerSpotAngle = 24f;
            linterna.color = new Color(1f, 0.95f, 0.85f);
            linterna.cullingMask = ~mascaraArma;
            linterna.shadows = CalidadGrafica.Nivel >= 2 ? LightShadows.Hard : LightShadows.None;
            linterna.shadowBias = 0.08f;
            linterna.renderMode = LightRenderMode.ForcePixel;

            // Luz suavecita solo para los brazos y el arma (que no queden negros)
            if (mascaraArma != 0)
            {
                GameObject b = new GameObject("LuzArmas");
                b.transform.SetParent(pj.PlayerCamera.transform, false);
                b.transform.localPosition = new Vector3(0.1f, 0.25f, 0.2f);
                luzArmas = b.AddComponent<Light>();
                luzArmas.type = LightType.Point;
                luzArmas.range = 2.5f;
                luzArmas.color = new Color(1f, 0.95f, 0.85f);
                luzArmas.cullingMask = mascaraArma;
                luzArmas.shadows = LightShadows.None;
            }
        }
        linterna.enabled = true;
        linterna.intensity = 0f;
        if (luzArmas != null) { luzArmas.enabled = true; luzArmas.intensity = 0f; }
    }

    IEnumerator TitilarYApagar()
    {
        // Los faroles parpadean un momento y se apagan
        float fin = Time.time + 1.6f;
        while (Time.time < fin)
        {
            bool prendido = Random.value > 0.5f;
            for (int i = 0; i < faroles.Count; i++) if (faroles[i] != null) faroles[i].intensity = prendido ? farolesIntensidad[i] : 0f;
            yield return new WaitForSeconds(Random.Range(0.04f, 0.16f));
        }
        foreach (Light l in faroles) if (l != null) l.intensity = 0f;
    }

    IEnumerator VolverLaLuz()
    {
        yield return new WaitForSeconds(1.2f);
        sonidoVarios.PlayOneShot(SonidoApagon(), 0.6f);
        for (int r = 0; r < 4; r++)
        {
            bool prendido = r % 2 == 1;
            for (int i = 0; i < faroles.Count; i++) if (faroles[i] != null) faroles[i].intensity = prendido ? farolesIntensidad[i] : 0f;
            yield return new WaitForSeconds(0.12f);
        }
        for (int i = 0; i < faroles.Count; i++) if (faroles[i] != null) faroles[i].intensity = farolesIntensidad[i];
    }

    // ---------------------------------------------------------------
    // Aguacero
    // ---------------------------------------------------------------

    float CantidadLluvia() => CalidadGrafica.Nivel == 0 ? 450f : CalidadGrafica.Nivel == 1 ? 900f : 1500f;

    void CrearLluvia()
    {
        if (lluvia == null)
        {
            PlayerCharacterController pj = FindAnyObjectByType<PlayerCharacterController>();
            if (pj == null) return;
            GameObject g = new GameObject("Lluvia");
            g.transform.SetParent(pj.transform, false);
            g.transform.localPosition = new Vector3(0f, 14f, 4f);
            lluvia = g.AddComponent<ParticleSystem>();
            lluvia.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = lluvia.main;
            main.loop = true;
            main.startLifetime = 1.1f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.04f);
            main.startColor = new Color(0.8f, 0.85f, 0.95f, 0.45f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 3000;
            main.gravityModifier = 0f;
            var vel = lluvia.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-1.5f, -1.5f);
            vel.y = new ParticleSystem.MinMaxCurve(-18f, -18f);
            vel.z = new ParticleSystem.MinMaxCurve(0.5f, 0.5f);
            var forma = lluvia.shape;
            forma.shapeType = ParticleSystemShapeType.Box;
            forma.scale = new Vector3(34f, 0.5f, 34f);
            var col = lluvia.collision;
            col.enabled = false;
            ParticleSystemRenderer r = g.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.045f;
            r.lengthScale = 1f;
            r.sharedMaterial = GranadaLanzada.MaterialParticulas();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;

            sonidoLluvia = gameObject.AddComponent<AudioSource>();
            sonidoLluvia.clip = SonidoLluvia();
            sonidoLluvia.loop = true;
            sonidoLluvia.spatialBlend = 0f;
            sonidoLluvia.volume = 0f;
            sonidoLluvia.Play();
            sonidoTrueno = gameObject.AddComponent<AudioSource>();
            sonidoTrueno.spatialBlend = 0f;
            sonidoTrueno.playOnAwake = false;
        }
        var em = lluvia.emission;
        em.rateOverTime = 0f;
        lluvia.Play();
    }

    IEnumerator Trueno()
    {
        // Relampago (dos destellos) y el trueno llega despues, segun que tan lejos cayo
        relampago = 1f;
        yield return new WaitForSeconds(0.09f);
        relampago = 0.1f;
        yield return new WaitForSeconds(0.07f);
        relampago = 0.8f;
        float distancia = Random.Range(0.3f, 2f);
        yield return new WaitForSeconds(distancia);
        if (sonidoTrueno != null) sonidoTrueno.PlayOneShot(SonidoTrueno(), Mathf.Lerp(1f, 0.55f, distancia / 2f));
        if (distancia < 0.8f) Sensaciones.Sacudir(0.25f);
    }

    // ---------------------------------------------------------------
    // Letreros
    // ---------------------------------------------------------------

    void CrearLetreros()
    {
        GameObject c = new GameObject("HUD_RondaEspecial", typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = c.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 55;
        CanvasScaler cs = c.GetComponent<CanvasScaler>();
        cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        cs.referenceResolution = new Vector2(1920, 1080);
        cs.matchWidthOrHeight = 0.5f;

        GameObject gt = new GameObject("Titulo", typeof(RectTransform), typeof(CanvasGroup));
        gt.transform.SetParent(c.transform, false);
        RectTransform rt = gt.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, 170f);
        rt.sizeDelta = new Vector2(1400f, 240f);
        grupoTitulo = gt.GetComponent<CanvasGroup>();
        grupoTitulo.alpha = 0f;
        grupoTitulo.blocksRaycasts = false;

        titulo = Texto(gt.transform, new Vector2(0f, 70f), 30, new Color(1f, 1f, 1f, 0.85f));
        TextMeshProUGUI grande = Texto(gt.transform, new Vector2(0f, 10f), 84, new Color(1f, 0.82f, 0.2f));
        grande.name = "Nombre";
        subtitulo = Texto(gt.transform, new Vector2(0f, -55f), 26, Color.white);
        nombreGrande = grande;

        // Etiqueta chiquita mientras dura la ronda (debajo de la barra de arriba)
        GameObject ge = new GameObject("Etiqueta", typeof(RectTransform));
        ge.transform.SetParent(c.transform, false);
        RectTransform re = ge.GetComponent<RectTransform>();
        re.anchorMin = re.anchorMax = re.pivot = new Vector2(0.5f, 1f);
        re.anchoredPosition = new Vector2(0f, -112f);
        re.sizeDelta = new Vector2(600f, 40f);
        etiqueta = ge.AddComponent<TextMeshProUGUI>();
        etiqueta.fontSize = 24;
        etiqueta.fontStyle = FontStyles.Bold;
        etiqueta.characterSpacing = 8f;
        etiqueta.alignment = TextAlignmentOptions.Center;
        etiqueta.color = new Color(1f, 0.82f, 0.2f);
        etiqueta.outlineWidth = 0.2f;
        etiqueta.outlineColor = new Color32(0, 0, 0, 220);
        etiqueta.raycastTarget = false;
        etiqueta.text = "";
    }

    TextMeshProUGUI nombreGrande;

    static TextMeshProUGUI Texto(Transform padre, Vector2 pos, float tam, Color color)
    {
        GameObject g = new GameObject("Texto", typeof(RectTransform));
        g.transform.SetParent(padre, false);
        RectTransform r = g.GetComponent<RectTransform>();
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = pos;
        r.sizeDelta = new Vector2(1400f, tam * 1.3f);
        TextMeshProUGUI t = g.AddComponent<TextMeshProUGUI>();
        t.fontSize = tam;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.color = color;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.outlineWidth = 0.22f;
        t.outlineColor = new Color32(0, 0, 0, 230);
        t.raycastTarget = false;
        return t;
    }

    void MostrarTitulo(string arriba, string nombre, string abajo)
    {
        if (titulo == null) return;
        titulo.text = arriba;
        nombreGrande.text = nombre;
        subtitulo.text = abajo;
        finTitulo = Time.time + 4.2f;
    }

    // ---------------------------------------------------------------
    // Sonidos hechos por codigo
    // ---------------------------------------------------------------

    static AudioClip sLluvia, sTrueno, sApagon;

    static AudioClip SonidoLluvia()
    {
        if (sLluvia != null) return sLluvia;
        const int hz = 44100;
        int n = hz * 3;
        float[] d = new float[n];
        float f1 = 0f, f2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float r = Random.value * 2f - 1f;
            f1 = Mathf.Lerp(f1, r, 0.35f);
            f2 = Mathf.Lerp(f2, r, 0.05f);
            float gota = Random.value < 0.0008f ? (Random.value * 2f - 1f) * 0.6f : 0f;
            d[i] = f1 * 0.35f + f2 * 0.5f + gota;
        }
        // Empatar el final con el principio para que el loop no suene
        int cruce = hz / 4;
        for (int i = 0; i < cruce; i++)
        {
            float t = i / (float)cruce;
            d[i] = d[i] * t + d[n - cruce + i] * (1f - t);
        }
        float[] recortado = new float[n - cruce];
        System.Array.Copy(d, 0, recortado, 0, recortado.Length);
        sLluvia = AudioClip.Create("Lluvia", recortado.Length, 1, hz, false);
        sLluvia.SetData(recortado, 0);
        return sLluvia;
    }

    static AudioClip SonidoTrueno()
    {
        if (sTrueno != null) return sTrueno;
        const int hz = 44100;
        int n = Mathf.CeilToInt(hz * 3.5f);
        float[] d = new float[n];
        float f = 0f, g = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)hz;
            float r = Random.value * 2f - 1f;
            f = Mathf.Lerp(f, r, 0.02f);
            g = Mathf.Lerp(g, r, 0.2f);
            float env = Mathf.Clamp01(t / 0.05f) * Mathf.Exp(-t * 1.1f) * (0.8f + 0.2f * Mathf.Sin(t * 9f));
            float chasquido = t < 0.25f ? g * Mathf.Exp(-t * 14f) * 0.8f : 0f;
            d[i] = Mathf.Clamp((f * 2.6f + chasquido) * env, -1f, 1f);
        }
        sTrueno = AudioClip.Create("Trueno", n, 1, hz, false);
        sTrueno.SetData(d, 0);
        return sTrueno;
    }

    static AudioClip SonidoApagon()
    {
        if (sApagon != null) return sApagon;
        const int hz = 44100;
        int n = Mathf.CeilToInt(hz * 0.9f);
        float[] d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)hz;
            // Zumbido electrico que se corta, con un "clac" al final
            float zumbido = Mathf.Sin(t * 2f * Mathf.PI * 120f) * 0.4f * (Mathf.Sin(t * 60f) > 0f ? 1f : 0.2f) * Mathf.Clamp01((0.7f - t) / 0.1f);
            float clac = t > 0.7f ? (Random.value * 2f - 1f) * Mathf.Exp(-(t - 0.7f) * 40f) : 0f;
            d[i] = Mathf.Clamp(zumbido + clac, -1f, 1f);
        }
        sApagon = AudioClip.Create("Apagon", n, 1, hz, false);
        sApagon.SetData(d, 0);
        return sApagon;
    }
}
