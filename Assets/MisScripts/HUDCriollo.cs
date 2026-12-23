using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using TMPro;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

// Partes del HUD estilo "Cachacos vs Costenos":
//  - Arriba al centro: [ RONDA 5 ]  reloj  [ COSTENOS: 8 ] con munequitos
//  - Arriba a la izquierda: minimapa con el nombre del mapa
//  - Arriba a la derecha: lista de bajas (quien mato a quien y con que)
//  - Abajo a la izquierda: caja del chaleco (al lado de la salud)
//  - Abajo a la derecha: dibujo del arma en la mano
// El HUDRondas lo agrega solo.
public class HUDCriollo : MonoBehaviour
{
    public static HUDCriollo Instancia { get; private set; }

    [Header("Nombres")]
    [Tooltip("Nombre del jugador en la lista de bajas")]
    public string nombreJugador = "Ruana_Guerrera";
    [Tooltip("Como se llama el bando de los enemigos (arriba a la derecha)")]
    public string nombreEnemigos = "COSTEÑOS";
    [Tooltip("Nombre del mapa debajo del minimapa. Vacio = nombre de la escena")]
    public string nombreMapa = "";

    [Header("Colores de los bandos")]
    public Color colorAliado = new Color(0.25f, 0.55f, 1f);
    public Color colorEnemigo = new Color(0.95f, 0.22f, 0.2f);
    public Color colorCaja = new Color(0.04f, 0.04f, 0.05f, 0.62f);

    [Header("Minimapa")]
    [Tooltip("Metros que se ven desde el centro hasta el borde")]
    public float radioMinimapa = 32f;

    [Header("Dibujos de las armas (se llenan solos)")]
    public GameObject iconoRifle;
    public GameObject iconoPistola;

    // Referencias
    GestorRondas rondas;
    GestorMejoras mejoras;
    PlayerCharacterController jugador;
    PlayerWeaponsManager armas;
    Health vidaJugador;
    CanvasGroup grupo;

    // Arriba al centro
    TextMeshProUGUI textoRonda, textoReloj, textoEnemigos, textoRecord, textoMasEnemigos;
    readonly List<Image[]> munecos = new List<Image[]>();
    const int MaxMunecos = 10;
    int rondaVista = -1;
    float inicioRonda;

    // Minimapa
    Camera camMapa;
    RenderTexture texMapa;
    RectTransform marcoMapa;
    RectTransform flechaJugador;
    readonly List<Image> puntos = new List<Image>();
    TipoSoldado[] enemigosMapa = new TipoSoldado[0];
    float proximaBusqueda;
    const float TamMapa = 190f;

    // Lista de bajas
    class Baja { public TextMeshProUGUI texto; public CanvasGroup grupo; public float tiempo; }
    readonly List<Baja> bajas = new List<Baja>();
    RectTransform contBajas;
    const int MaxBajas = 5;
    const float DuracionBaja = 7f;
    GameObject ultimoQueMeDisparo;

    // Barra del jefe
    CanvasGroup grupoJefe;
    TextMeshProUGUI textoJefe, textoAturdido;
    RectTransform barraJefe, estelaJefe;
    float estelaJefeValor = 1f;
    const float AnchoBarraJefe = 640f;

    // Chaleco
    TextMeshProUGUI textoChaleco;
    RectTransform barraChaleco;
    const float AnchoBarraChaleco = 206f;

    // Dibujo del arma
    RawImage iconoArma;
    readonly Dictionary<WeaponController, RenderTexture> iconos = new Dictionary<WeaponController, RenderTexture>();
    readonly HashSet<WeaponController> creandoIcono = new HashSet<WeaponController>();
    const int CapaIconos = 31;

    void Awake()
    {
        Instancia = this;
    }

    void OnDestroy()
    {
        if (Instancia == this) Instancia = null;
        if (texMapa != null) texMapa.Release();
        foreach (RenderTexture rt in iconos.Values) if (rt != null) rt.Release();
    }

    void Start()
    {
#if UNITY_EDITOR
        const string carpeta = "Assets/Low Poly Weapons VOL.1/Prefabs/";
        if (iconoRifle == null) iconoRifle = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(carpeta + "M4_8.prefab");
        if (iconoPistola == null) iconoPistola = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(carpeta + "M1911.prefab");
#endif
        rondas = GetComponent<GestorRondas>();
        if (rondas == null) rondas = FindAnyObjectByType<GestorRondas>();
        mejoras = FindAnyObjectByType<GestorMejoras>();
        jugador = FindAnyObjectByType<PlayerCharacterController>();
        if (jugador != null)
        {
            armas = jugador.GetComponent<PlayerWeaponsManager>();
            vidaJugador = jugador.GetComponent<Health>();
            if (vidaJugador != null)
            {
                vidaJugador.OnDamaged += (dano, fuente) => { if (fuente != null) ultimoQueMeDisparo = fuente; };
                vidaJugador.OnDie += AlMorirJugador;
            }
            if (jugador.GetComponent<Chaleco>() == null) jugador.gameObject.AddComponent<Chaleco>();
        }

        string guardado = PlayerPrefs.GetString("NombreJugador", "");
        if (!string.IsNullOrEmpty(guardado)) nombreJugador = guardado;
        if (string.IsNullOrEmpty(nombreMapa)) nombreMapa = SceneManager.GetActiveScene().name.ToUpper();

        CrearInterfaz();
        CrearCamaraMinimapa();

        // Calidad grafica automatica (F10 para cambiarla)
        if (GetComponent<CalidadGrafica>() == null) gameObject.AddComponent<CalidadGrafica>();
    }

    // ---------------------------------------------------------------
    // Construir
    // ---------------------------------------------------------------

    void CrearInterfaz()
    {
        GameObject canvasObj = new GameObject("HUD_Criollo", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        Canvas canvas = canvasObj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 49;
        CanvasScaler escala = canvasObj.GetComponent<CanvasScaler>();
        escala.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        escala.referenceResolution = new Vector2(1920, 1080);
        escala.matchWidthOrHeight = 0.5f;
        grupo = canvasObj.GetComponent<CanvasGroup>();
        grupo.blocksRaycasts = false;
        grupo.interactable = false;
        Transform raiz = canvasObj.transform;

        // ----- Arriba al centro -----
        Vector2 arriba = new Vector2(0.5f, 1f);
        Panel(raiz, "CajaReloj", arriba, new Vector2(0, -28), new Vector2(150, 50), new Color(0.12f, 0.12f, 0.13f, 0.85f)).pivot = new Vector2(0.5f, 1f);
        textoReloj = Texto(raiz, "Reloj", arriba, new Vector2(0, -28), new Vector2(150, 50), 34, TextAlignmentOptions.Center, Color.white);
        textoReloj.rectTransform.pivot = new Vector2(0.5f, 1f);

        textoRonda = Texto(raiz, "Ronda", arriba, new Vector2(-95, -28), new Vector2(380, 50), 34, TextAlignmentOptions.Right, colorAliado);
        textoRonda.rectTransform.pivot = new Vector2(1f, 1f);
        textoEnemigos = Texto(raiz, "Enemigos", arriba, new Vector2(95, -28), new Vector2(420, 50), 34, TextAlignmentOptions.Left, colorEnemigo);
        textoEnemigos.rectTransform.pivot = new Vector2(0f, 1f);

        textoRecord = Texto(raiz, "Record", arriba, new Vector2(-95, -82), new Vector2(380, 30), 20, TextAlignmentOptions.Right, new Color(colorAliado.r, colorAliado.g, colorAliado.b, 0.85f));
        textoRecord.rectTransform.pivot = new Vector2(1f, 1f);

        // Munequitos de los enemigos que quedan
        for (int i = 0; i < MaxMunecos; i++)
        {
            float x = 130f + i * 24f;
            RectTransform cabeza = Panel(raiz, "MunecoCabeza" + i, arriba, new Vector2(x, -86), new Vector2(9, 9), colorEnemigo);
            cabeza.pivot = new Vector2(0.5f, 1f);
            RectTransform cuerpo = Panel(raiz, "MunecoCuerpo" + i, arriba, new Vector2(x, -97), new Vector2(17, 11), colorEnemigo);
            cuerpo.pivot = new Vector2(0.5f, 1f);
            munecos.Add(new[] { cabeza.GetComponent<Image>(), cuerpo.GetComponent<Image>() });
        }
        textoMasEnemigos = Texto(raiz, "MasEnemigos", arriba, new Vector2(130f + MaxMunecos * 24f - 8f, -84), new Vector2(80, 30), 20, TextAlignmentOptions.Left, colorEnemigo);
        textoMasEnemigos.rectTransform.pivot = new Vector2(0f, 1f);

        // ----- Barra del jefe (debajo de la barra de arriba) -----
        GameObject gj = new GameObject("BarraJefe", typeof(RectTransform), typeof(CanvasGroup));
        gj.transform.SetParent(raiz, false);
        RectTransform rgj = gj.GetComponent<RectTransform>();
        rgj.anchorMin = rgj.anchorMax = rgj.pivot = new Vector2(0.5f, 1f);
        rgj.anchoredPosition = new Vector2(0f, -128f);
        rgj.sizeDelta = new Vector2(AnchoBarraJefe + 8f, 60f);
        grupoJefe = gj.GetComponent<CanvasGroup>();
        grupoJefe.alpha = 0f;
        textoJefe = Texto(gj.transform, "NombreJefe", new Vector2(0.5f, 1f), Vector2.zero, new Vector2(AnchoBarraJefe, 30f), 24, TextAlignmentOptions.Center, Color.white);
        textoAturdido = Texto(gj.transform, "Aturdido", new Vector2(0.5f, 0f), new Vector2(0f, -30f), new Vector2(AnchoBarraJefe, 30f), 22, TextAlignmentOptions.Center, new Color(1f, 0.85f, 0.2f));
        Panel(gj.transform, "FondoJefe", new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(AnchoBarraJefe + 6f, 18f), new Color(0f, 0f, 0f, 0.75f)).pivot = new Vector2(0.5f, 0f);
        estelaJefe = Panel(gj.transform, "EstelaJefe", new Vector2(0f, 0f), new Vector2(7f, 7f), new Vector2(AnchoBarraJefe, 12f), new Color(1f, 1f, 1f, 0.6f));
        barraJefe = Panel(gj.transform, "VidaJefe", new Vector2(0f, 0f), new Vector2(7f, 7f), new Vector2(AnchoBarraJefe, 12f), colorEnemigo);

        // ----- Minimapa (arriba a la izquierda) -----
        Vector2 arribaIzq = new Vector2(0f, 1f);
        RectTransform borde = Panel(raiz, "BordeMinimapa", arribaIzq, new Vector2(36, -26), new Vector2(TamMapa + 8, TamMapa + 8), new Color(0.05f, 0.05f, 0.05f, 0.9f));
        GameObject marco = new GameObject("Minimapa", typeof(RectTransform), typeof(RectMask2D));
        marco.transform.SetParent(borde, false);
        marcoMapa = marco.GetComponent<RectTransform>();
        marcoMapa.anchorMin = marcoMapa.anchorMax = marcoMapa.pivot = new Vector2(0.5f, 0.5f);
        marcoMapa.sizeDelta = new Vector2(TamMapa, TamMapa);

        GameObject imgMapa = new GameObject("ImagenMapa", typeof(RectTransform), typeof(RawImage));
        imgMapa.transform.SetParent(marcoMapa, false);
        RectTransform rtImg = imgMapa.GetComponent<RectTransform>();
        rtImg.anchorMin = Vector2.zero; rtImg.anchorMax = Vector2.one;
        rtImg.offsetMin = Vector2.zero; rtImg.offsetMax = Vector2.zero;
        texMapa = new RenderTexture(256, 256, 16, RenderTextureFormat.ARGB32);
        texMapa.name = "TexturaMinimapa";
        RawImage riMapa = imgMapa.GetComponent<RawImage>();
        riMapa.texture = texMapa;
        riMapa.raycastTarget = false;

        // Flecha del jugador: punto azul con nariz blanca hacia donde mira
        GameObject f = new GameObject("Jugador", typeof(RectTransform));
        f.transform.SetParent(marcoMapa, false);
        flechaJugador = f.GetComponent<RectTransform>();
        flechaJugador.anchorMin = flechaJugador.anchorMax = flechaJugador.pivot = new Vector2(0.5f, 0.5f);
        RectTransform nariz = Panel(flechaJugador, "Nariz", new Vector2(0.5f, 0.5f), new Vector2(0, 7), new Vector2(3, 9), Color.white);
        nariz.pivot = new Vector2(0.5f, 0f);
        RectTransform puntoAzul = Panel(flechaJugador, "Punto", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12, 12), colorAliado);
        puntoAzul.pivot = new Vector2(0.5f, 0.5f);
        Outline contorno = puntoAzul.gameObject.AddComponent<Outline>();
        contorno.effectColor = Color.white;
        contorno.effectDistance = new Vector2(1.5f, 1.5f);

        Texto(raiz, "NombreMapa", arribaIzq, new Vector2(36, -TamMapa - 40), new Vector2(TamMapa + 8, 30), 19, TextAlignmentOptions.Center, Color.white).text = nombreMapa;

        // ----- Lista de bajas (arriba a la derecha) -----
        GameObject cb = new GameObject("ListaBajas", typeof(RectTransform));
        cb.transform.SetParent(raiz, false);
        contBajas = cb.GetComponent<RectTransform>();
        contBajas.anchorMin = contBajas.anchorMax = contBajas.pivot = new Vector2(1f, 1f);
        contBajas.anchoredPosition = new Vector2(-40, -30);
        contBajas.sizeDelta = new Vector2(700, 40 * MaxBajas);

        // ----- Chaleco (abajo a la izquierda, al lado de la salud) -----
        Vector2 abajoIzq = Vector2.zero;
        Panel(raiz, "CajaChaleco", abajoIzq, new Vector2(284, 40), new Vector2(230, 66), colorCaja);
        Texto(raiz, "EtiquetaChaleco", abajoIzq, new Vector2(300, 52), new Vector2(130, 40), 22, TextAlignmentOptions.BottomLeft, new Color(0.75f, 0.82f, 0.95f)).text = "CHALECO";
        textoChaleco = Texto(raiz, "Chaleco", abajoIzq, new Vector2(394, 50), new Vector2(104, 50), 44, TextAlignmentOptions.BottomRight, Color.white);
        Panel(raiz, "FondoBarraChaleco", abajoIzq, new Vector2(296, 44), new Vector2(AnchoBarraChaleco, 4), new Color(1f, 1f, 1f, 0.15f));
        barraChaleco = Panel(raiz, "BarraChaleco", abajoIzq, new Vector2(296, 44), new Vector2(AnchoBarraChaleco, 4), new Color(0.6f, 0.75f, 1f));

        // ----- Dibujo del arma (dentro de la caja del arma del HUDRondas) -----
        GameObject ia = new GameObject("DibujoArma", typeof(RectTransform), typeof(RawImage));
        ia.transform.SetParent(raiz, false);
        RectTransform rtIa = ia.GetComponent<RectTransform>();
        rtIa.anchorMin = rtIa.anchorMax = rtIa.pivot = new Vector2(1f, 0f);
        rtIa.anchoredPosition = new Vector2(-56, 154);
        rtIa.sizeDelta = new Vector2(228, 66);
        iconoArma = ia.GetComponent<RawImage>();
        iconoArma.raycastTarget = false;
        iconoArma.enabled = false;
    }

    void CrearCamaraMinimapa()
    {
        GameObject c = new GameObject("CamaraMinimapa");
        camMapa = c.AddComponent<Camera>();
        camMapa.orthographic = true;
        camMapa.orthographicSize = radioMinimapa;
        camMapa.clearFlags = CameraClearFlags.SolidColor;
        camMapa.backgroundColor = new Color(0.15f, 0.2f, 0.13f, 1f);
        int capaUI = LayerMask.NameToLayer("UI");
        int mascara = ~(1 << CapaIconos);
        if (capaUI >= 0) mascara &= ~(1 << capaUI);
        camMapa.cullingMask = mascara;
        camMapa.nearClipPlane = 0.5f;
        camMapa.farClipPlane = 250f;
        camMapa.depth = -50;
        camMapa.allowHDR = false;
        camMapa.allowMSAA = false;
        camMapa.useOcclusionCulling = false;
        camMapa.targetTexture = texMapa;
        UniversalAdditionalCameraData datos = camMapa.GetUniversalAdditionalCameraData();
        if (datos != null)
        {
            datos.renderShadows = false;
            datos.renderPostProcessing = false;
        }
        c.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // norte arriba
    }

    // ---------------------------------------------------------------
    // Lo llaman otros scripts
    // ---------------------------------------------------------------

    // Agrega una linea a la lista de bajas
    public void RegistrarBaja(string asesino, bool asesinoAliado, string arma, string victima, bool victimaAliada)
    {
        if (contBajas == null) return;

        TextMeshProUGUI t = Texto(contBajas, "Baja", new Vector2(1f, 1f), Vector2.zero, new Vector2(700, 36), 24, TextAlignmentOptions.Right, Color.white);
        string cA = "#" + ColorUtility.ToHtmlStringRGB(asesinoAliado ? colorAliado : colorEnemigo);
        string cV = "#" + ColorUtility.ToHtmlStringRGB(victimaAliada ? colorAliado : colorEnemigo);
        t.text = "<color=" + cA + ">" + asesino + "</color>  <color=#D8D8D8><size=80%>[" + arma + "]</size></color>  <color=" + cV + ">" + victima + "</color>";

        CanvasGroup cg = t.gameObject.AddComponent<CanvasGroup>();
        bajas.Insert(0, new Baja { texto = t, grupo = cg, tiempo = Time.time });
        while (bajas.Count > MaxBajas)
        {
            Destroy(bajas[bajas.Count - 1].texto.gameObject);
            bajas.RemoveAt(bajas.Count - 1);
        }
    }

    // Para que la lista de bajas diga MACHETE, GRANADA, TOTE o MOLOTOV
    static string armaForzada;
    static float finArmaForzada;
    public static void ForzarArma(string nombre, float segundos)
    {
        armaForzada = nombre;
        finArmaForzada = Time.time + segundos;
    }

    // Nombre corto del arma que el jugador tiene en la mano
    public string ArmaDelJugador()
    {
        if (Time.time < finArmaForzada && !string.IsNullOrEmpty(armaForzada)) return armaForzada;
        WeaponController a = armas != null ? armas.GetActiveWeapon() : null;
        if (a == null) return "ARMA";
        string n = string.IsNullOrEmpty(a.WeaponName) ? a.name.Replace("Arma_", "").Replace("(Clone)", "") : a.WeaponName;
        return n.ToUpper();
    }

    void AlMorirJugador()
    {
        string asesino = "Un costeño";
        string arma = "ARMA";
        if (ultimoQueMeDisparo != null)
        {
            TipoSoldado t = ultimoQueMeDisparo.GetComponentInParent<TipoSoldado>();
            if (t != null)
            {
                asesino = t.NombreEnemigo;
                arma = t.NombreArma;
            }
        }
        RegistrarBaja(asesino, false, arma, nombreJugador, true);
    }

    // ---------------------------------------------------------------
    // Actualizar
    // ---------------------------------------------------------------

    void Update()
    {
        if (grupo == null) return;
        bool oculto = (mejoras != null && mejoras.Eligiendo) || TiendaArmas.AlgunaAbierta;
        grupo.alpha = oculto ? 0f : 1f;

        ActualizarArriba();
        ActualizarJefe();
        ActualizarBajas();
        ActualizarChaleco();
        ActualizarIconoArma();
    }

    void LateUpdate()
    {
        ActualizarMinimapa();
    }

    void ActualizarArriba()
    {
        string corA = "<color=#" + ColorUtility.ToHtmlStringRGB(colorAliado) + ">[</color>";
        string corC = "<color=#" + ColorUtility.ToHtmlStringRGB(colorAliado) + ">]</color>";
        string rojoA = "<color=#" + ColorUtility.ToHtmlStringRGB(colorEnemigo) + ">[</color>";
        string rojoC = "<color=#" + ColorUtility.ToHtmlStringRGB(colorEnemigo) + ">]</color>";

        if (rondas == null)
        {
            textoRonda.text = textoEnemigos.text = textoReloj.text = textoRecord.text = textoMasEnemigos.text = "";
            foreach (Image[] m in munecos) { m[0].enabled = m[1].enabled = false; }
            return;
        }

        if (rondas.RondaActual != rondaVista)
        {
            rondaVista = rondas.RondaActual;
            inicioRonda = Time.time;
        }

        int ronda = Mathf.Max(0, rondas.RondaActual);
        textoRonda.text = corA + " <color=white>RONDA</color> " + (rondas.Preparando ? "–" : ronda.ToString()) + " " + corC;
        int quedan = rondas.Preparando ? 0 : rondas.EnemigosRestantes;
        textoEnemigos.text = rojoA + " " + nombreEnemigos + ": <color=white>" + quedan + "</color> " + rojoC;
        textoRecord.text = "RÉCORD  " + rondas.Record;

        // Reloj: tiempo de la ronda, o cuenta regresiva en el descanso
        float segundos;
        if (rondas.Preparando) { textoReloj.text = "0:00"; segundos = -1f; }
        else if (rondas.EnDescanso) segundos = Mathf.Ceil(rondas.TiempoRestanteDescanso);
        else segundos = Time.time - inicioRonda;
        if (segundos >= 0f)
        {
            int s = Mathf.FloorToInt(segundos);
            textoReloj.text = (s / 60) + ":" + (s % 60).ToString("00");
            textoReloj.color = rondas.EnDescanso ? new Color(1f, 0.85f, 0.35f) : Color.white;
        }

        for (int i = 0; i < munecos.Count; i++)
        {
            bool vivo = i < quedan;
            munecos[i][0].enabled = munecos[i][1].enabled = vivo;
        }
        textoMasEnemigos.text = quedan > MaxMunecos ? "+" + (quedan - MaxMunecos) : "";
    }

    void ActualizarJefe()
    {
        JefeColoso j = JefeColoso.Activo;
        bool hay = j != null && j.Vida != null && j.Vida.CurrentHealth > 0f;
        grupoJefe.alpha = Mathf.MoveTowards(grupoJefe.alpha, hay ? 1f : 0f, Time.deltaTime * 3f);
        if (!hay) return;

        float p = Mathf.Clamp01(j.Vida.CurrentHealth / Mathf.Max(1f, j.Vida.MaxHealth));
        estelaJefeValor = p < estelaJefeValor ? Mathf.MoveTowards(estelaJefeValor, p, Time.deltaTime * 0.35f) : p;
        barraJefe.sizeDelta = new Vector2(AnchoBarraJefe * p, barraJefe.sizeDelta.y);
        estelaJefe.sizeDelta = new Vector2(AnchoBarraJefe * estelaJefeValor, estelaJefe.sizeDelta.y);
        textoJefe.text = j.Nombre;
        barraJefe.GetComponent<Image>().color = j.EstaAturdido ? new Color(1f, 0.85f, 0.2f) : colorEnemigo;
        textoAturdido.text = j.EstaAturdido && Mathf.Repeat(Time.time * 3f, 1f) < 0.7f ? "¡ATURDIDO! DAÑO DOBLE" : "";
    }

    void ActualizarBajas()
    {
        for (int i = bajas.Count - 1; i >= 0; i--)
        {
            Baja b = bajas[i];
            float edad = Time.time - b.tiempo;
            if (edad > DuracionBaja)
            {
                Destroy(b.texto.gameObject);
                bajas.RemoveAt(i);
                continue;
            }
            b.grupo.alpha = edad > DuracionBaja - 1f ? DuracionBaja - edad : 1f;
            RectTransform rt = b.texto.rectTransform;
            rt.anchoredPosition = Vector2.Lerp(rt.anchoredPosition, new Vector2(0f, -40f * i), Time.deltaTime * 12f);
        }
    }

    void ActualizarChaleco()
    {
        Chaleco ch = Chaleco.Instancia;
        float actual = ch != null ? ch.Actual : 0f;
        float max = ch != null ? Mathf.Max(1f, ch.Maximo) : 100f;
        textoChaleco.text = Mathf.CeilToInt(actual).ToString();
        textoChaleco.color = actual <= 0f ? new Color(1f, 1f, 1f, 0.4f) : Color.white;
        barraChaleco.sizeDelta = new Vector2(AnchoBarraChaleco * Mathf.Clamp01(actual / max), barraChaleco.sizeDelta.y);
    }

    void ActualizarMinimapa()
    {
        if (camMapa == null || jugador == null) return;

        Vector3 p = jugador.transform.position;
        camMapa.transform.position = new Vector3(p.x, p.y + 60f, p.z);
        camMapa.orthographicSize = radioMinimapa;

        float escala = TamMapa / (2f * radioMinimapa);
        flechaJugador.localRotation = Quaternion.Euler(0f, 0f, -jugador.transform.eulerAngles.y);

        if (Time.time >= proximaBusqueda)
        {
            proximaBusqueda = Time.time + 0.25f;
            enemigosMapa = FindObjectsByType<TipoSoldado>(FindObjectsSortMode.None);
        }

        int usados = 0;
        foreach (TipoSoldado e in enemigosMapa)
        {
            if (e == null || !e.isActiveAndEnabled) continue;
            Vector3 d = e.transform.position - p;
            Vector2 pos = new Vector2(d.x, d.z) * escala;
            if (Mathf.Abs(pos.x) > TamMapa * 0.5f - 4f || Mathf.Abs(pos.y) > TamMapa * 0.5f - 4f) continue;

            if (usados >= puntos.Count)
            {
                RectTransform r = Panel(marcoMapa, "Enemigo", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(9, 9), colorEnemigo);
                r.pivot = new Vector2(0.5f, 0.5f);
                puntos.Add(r.GetComponent<Image>());
            }
            Image img = puntos[usados++];
            img.enabled = true;
            img.rectTransform.anchoredPosition = pos;
        }
        for (int i = usados; i < puntos.Count; i++) puntos[i].enabled = false;
        flechaJugador.SetAsLastSibling();
    }

    // ---------------------------------------------------------------
    // Dibujo del arma: se "fotografia" el modelo una sola vez en blanco
    // ---------------------------------------------------------------

    void ActualizarIconoArma()
    {
        WeaponController activa = armas != null ? armas.GetActiveWeapon() : null;
        if (activa == null) { iconoArma.enabled = false; return; }

        if (iconos.TryGetValue(activa, out RenderTexture rt) && rt != null)
        {
            iconoArma.texture = rt;
            iconoArma.enabled = true;
            return;
        }

        iconoArma.enabled = false;
        if (creandoIcono.Contains(activa)) return;

        string n = (activa.WeaponName + " " + activa.name).ToUpper();
        bool pistola = n.Contains("1911") || n.Contains("USP") || n.Contains("PISTOL");
        GameObject modelo = pistola ? iconoPistola : iconoRifle;
        if (modelo == null) return;
        creandoIcono.Add(activa);
        StartCoroutine(CrearIcono(activa, modelo));
    }

    IEnumerator CrearIcono(WeaponController arma, GameObject modelo)
    {
        GameObject copia = Instantiate(modelo, new Vector3(0f, -3000f, 0f), Quaternion.identity);
        foreach (Collider col in copia.GetComponentsInChildren<Collider>(true)) Destroy(col);
        foreach (Rigidbody rb in copia.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
        foreach (MonoBehaviour mb in copia.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);

        Shader sin = Shader.Find("Universal Render Pipeline/Unlit");
        Material blanco = new Material(sin != null ? sin : Shader.Find("Sprites/Default"));
        blanco.color = new Color(0.88f, 0.88f, 0.88f, 1f);
        if (blanco.HasProperty("_BaseColor")) blanco.SetColor("_BaseColor", new Color(0.88f, 0.88f, 0.88f, 1f));

        Renderer[] partes = copia.GetComponentsInChildren<Renderer>(true);
        if (partes.Length == 0) { Destroy(copia); yield break; }
        foreach (Transform t in copia.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = CapaIconos;
        foreach (Renderer r in partes)
        {
            Material[] m = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < m.Length; i++) m[i] = blanco;
            r.sharedMaterials = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        Bounds b = partes[0].bounds;
        foreach (Renderer r in partes) b.Encapsulate(r.bounds);

        // Mirar el arma de lado: por su eje mas delgado
        Vector3[] ejes = { Vector3.right, Vector3.up, Vector3.forward };
        float[] tam = { b.size.x, b.size.y, b.size.z };
        int largo = 0, delgado = 0;
        for (int i = 1; i < 3; i++)
        {
            if (tam[i] > tam[largo]) largo = i;
            if (tam[i] < tam[delgado]) delgado = i;
        }
        int medio = 3 - largo - delgado;
        if (largo == delgado) { delgado = 2; medio = 1; }

        const int ancho = 320, alto = 128;
        RenderTexture rt = new RenderTexture(ancho, alto, 16, RenderTextureFormat.ARGB32);
        rt.name = "Icono_" + arma.name;

        GameObject camObj = new GameObject("CamaraIcono");
        Camera cam = camObj.AddComponent<Camera>();
        cam.orthographic = true;
        float aspecto = (float)ancho / alto;
        cam.orthographicSize = Mathf.Max(tam[medio] * 0.5f, tam[largo] * 0.5f / aspecto) * 1.12f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.cullingMask = 1 << CapaIconos;
        cam.allowHDR = false;
        cam.allowMSAA = false;
        cam.depth = -60;
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = 50f;
        cam.targetTexture = rt;
        UniversalAdditionalCameraData datos = cam.GetUniversalAdditionalCameraData();
        if (datos != null) { datos.renderShadows = false; datos.renderPostProcessing = false; }
        camObj.transform.position = b.center - ejes[delgado] * 10f;
        camObj.transform.rotation = Quaternion.LookRotation(ejes[delgado], ejes[medio]);

        yield return null;
        yield return new WaitForEndOfFrame();

        cam.targetTexture = null;
        Destroy(camObj);
        Destroy(copia);
        iconos[arma] = rt;
        creandoIcono.Remove(arma);
    }

    // ---------------------------------------------------------------
    // Ayudas para crear UI
    // ---------------------------------------------------------------

    RectTransform Panel(Transform padre, string nombre, Vector2 ancla, Vector2 posicion, Vector2 tamano, Color color)
    {
        GameObject obj = new GameObject(nombre, typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(padre, false);
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = ancla;
        rt.anchorMax = ancla;
        rt.pivot = ancla;
        rt.anchoredPosition = posicion;
        rt.sizeDelta = tamano;
        Image img = obj.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return rt;
    }

    TextMeshProUGUI Texto(Transform padre, string nombre, Vector2 ancla, Vector2 posicion, Vector2 tamano,
                          float tamanoLetra, TextAlignmentOptions alineacion, Color color)
    {
        GameObject obj = new GameObject(nombre, typeof(RectTransform));
        obj.transform.SetParent(padre, false);
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = ancla;
        rt.anchorMax = ancla;
        rt.pivot = ancla;
        rt.anchoredPosition = posicion;
        rt.sizeDelta = tamano;

        TextMeshProUGUI t = obj.AddComponent<TextMeshProUGUI>();
        t.fontSize = tamanoLetra;
        t.alignment = alineacion;
        t.fontStyle = FontStyles.Bold;
        t.color = color;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.richText = true;
        t.outlineWidth = 0.18f;
        t.outlineColor = new Color32(0, 0, 0, 220);
        t.text = "";
        return t;
    }
}
