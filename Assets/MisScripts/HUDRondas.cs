using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

// HUD completo del juego por rondas, estilo militar.
// Arma toda la interfaz por codigo y esconde el HUD de la plantilla.
// El GestorRondas lo agrega solo si no esta.
public class HUDRondas : MonoBehaviour
{
    public static HUDRondas Instancia { get; private set; }

    [Header("Colores")]
    public Color colorTexto = new Color(0.93f, 0.91f, 0.85f);
    public Color colorAcento = new Color(0.80f, 0.70f, 0.45f);
    public Color colorPeligro = new Color(0.85f, 0.18f, 0.15f);
    public Color colorFondo = new Color(0f, 0f, 0f, 0.45f);
    public Color colorCaja = new Color(0.04f, 0.04f, 0.05f, 0.62f);

    [Header("Opciones")]
    [Tooltip("Esconder la barra de vida, brujula, mira y avisos de la plantilla")]
    public bool ocultarHUDPlantilla = true;
    public float duracionAnuncio = 2.5f;

    // Referencias del juego
    GestorRondas rondas;
    GestorPowerUps powerUps;
    GestorMejoras mejoras;
    Health vidaJugador;
    PlayerCharacterController jugador;
    PlayerWeaponsManager armas;

    // Vida
    RectTransform barraVida;
    RectTransform barraVidaEstela;
    TextMeshProUGUI textoVida;
    float estela = 1f;
    float esperaEstela;
    const float AnchoBarraVida = 206f;

    // Puntos
    TextMeshProUGUI textoPuntos;
    TextMeshProUGUI textoPuntosCambio;
    int acumuladoCambio;
    float ultimoCambioVisto = -100f;

    // Arma y municion
    TextMeshProUGUI textoArma;
    TextMeshProUGUI textoMunicion;
    TextMeshProUGUI textoRanuras;
    RectTransform barraCargador;
    TextMeshProUGUI textoAvisoRecarga;
    const float AnchoBarraCargador = 236f;

    // Ronda
    TextMeshProUGUI textoRonda;
    TextMeshProUGUI textoEnemigos;
    TextMeshProUGUI textoRecord;

    // Centro
    TextMeshProUGUI textoAnuncio;
    TextMeshProUGUI textoSubAnuncio;
    TextMeshProUGUI textoMensaje;
    TextMeshProUGUI textoEfectos;
    RectTransform[] mira = new RectTransform[4];
    Image puntoMira;
    Image puntoRojo;
    RectTransform raizCanvas;
    CanvasGroup grupoVistaMira;
    RectTransform circuloMira;
    RectTransform franjaIzq;
    RectTransform franjaDer;
    Image[] marcaImpacto = new Image[4];
    RawImage vineta;

    // Estado
    int ultimaRonda;
    float inicioAnuncio = -100f;
    string avisoAmenaza = "";
    float inicioAmenaza = -100f;
    float apertura;
    float patadaMira;
    float tiempoImpacto = -100f;
    bool impactoMortal;
    float destelloDano;
    WeaponController armaSuscrita;

    void Awake()
    {
        Instancia = this;
    }

    void OnDestroy()
    {
        if (Instancia == this) Instancia = null;
        if (armaSuscrita != null) armaSuscrita.OnShoot -= AlDisparar;
    }

    void Start()
    {
        rondas = GetComponent<GestorRondas>();
        if (rondas == null) rondas = FindAnyObjectByType<GestorRondas>();
        powerUps = FindAnyObjectByType<GestorPowerUps>();
        mejoras = FindAnyObjectByType<GestorMejoras>();

        jugador = FindAnyObjectByType<PlayerCharacterController>();
        if (jugador != null)
        {
            vidaJugador = jugador.GetComponent<Health>();
            armas = jugador.GetComponent<PlayerWeaponsManager>();
            if (vidaJugador != null) vidaJugador.OnDamaged += (dano, fuente) => destelloDano = 0.6f;
        }

        if (ocultarHUDPlantilla) OcultarHUDPlantilla();
        CrearInterfaz();

        // Minimapa, barra de arriba, lista de bajas, chaleco y dibujo del arma
        if (GetComponent<HUDCriollo>() == null) gameObject.AddComponent<HUDCriollo>();
    }

    // ---------------------------------------------------------------
    // Esconder el HUD de la plantilla
    // ---------------------------------------------------------------

    void OcultarHUDPlantilla()
    {
        HashSet<string> tipos = new HashSet<string>
        {
            "PlayerHealthBar", "WeaponHUDManager", "AmmoCounter",
            "NotificationHUDManager", "ObjectiveHUDManger", "ObjectiveHUDManager", "CrosshairManager",
            "FeedbackFlashHUD", "JetpackCounter", "StanceHUD"
        };

        foreach (MonoBehaviour mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null || mb == this) continue;
            if (tipos.Contains(mb.GetType().Name)) mb.gameObject.SetActive(false);
        }

        // La brujula no se puede apagar (los soldados la buscan al aparecer),
        // asi que la dejamos funcionando pero invisible
        foreach (MonoBehaviour mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb != null && mb.GetType().Name == "Compass")
            {
                CanvasGroup grupo = mb.GetComponent<CanvasGroup>();
                if (grupo == null) grupo = mb.gameObject.AddComponent<CanvasGroup>();
                grupo.alpha = 0f;
                grupo.blocksRaycasts = false;
            }
        }

        // El aviso "Tab  Pause/Options"
        foreach (TMP_Text t in FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
        {
            if (t == null || t.text == null) continue;
            if (!t.text.Contains("Pause/Options")) continue;

            Transform contenedor = t.transform.parent;
            t.gameObject.SetActive(false);
            if (contenedor != null && contenedor.GetComponent<Canvas>() == null)
            {
                foreach (Transform hermano in contenedor)
                {
                    TMP_Text th = hermano.GetComponentInChildren<TMP_Text>(true);
                    if (th != null && th.text.Trim() == "Tab") hermano.gameObject.SetActive(false);
                }
            }
        }
    }

    // ---------------------------------------------------------------
    // Construir la interfaz
    // ---------------------------------------------------------------

    void CrearInterfaz()
    {
        GameObject canvasObj = new GameObject("HUD_Rondas", typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = canvasObj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        CanvasScaler escala = canvasObj.GetComponent<CanvasScaler>();
        escala.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        escala.referenceResolution = new Vector2(1920, 1080);
        escala.matchWidthOrHeight = 0.5f;
        Transform raiz = canvasObj.transform;
        raizCanvas = canvasObj.GetComponent<RectTransform>();

        // Bordes rojos (va primero para quedar detras de todo)
        GameObject vinetaObj = new GameObject("Vineta", typeof(RectTransform), typeof(RawImage));
        vinetaObj.transform.SetParent(raiz, false);
        RectTransform rtV = vinetaObj.GetComponent<RectTransform>();
        rtV.anchorMin = Vector2.zero;
        rtV.anchorMax = Vector2.one;
        rtV.offsetMin = Vector2.zero;
        rtV.offsetMax = Vector2.zero;
        vineta = vinetaObj.GetComponent<RawImage>();
        vineta.texture = CrearTexturaVineta();
        vineta.color = new Color(colorPeligro.r, colorPeligro.g, colorPeligro.b, 0f);
        vineta.raycastTarget = false;

        CrearVistaMira(raiz);

        // --- Vida (abajo a la izquierda, en caja) ---
        Vector2 abajoIzq = new Vector2(0f, 0f);
        Panel(raiz, "CajaVida", abajoIzq, new Vector2(40, 40), new Vector2(230, 66), colorCaja);
        Texto(raiz, "EtiquetaVida", abajoIzq, new Vector2(56, 52), new Vector2(130, 40), 22, TextAlignmentOptions.BottomLeft, colorAcento).text = "<size=140%>+</size> SALUD";
        textoVida = Texto(raiz, "Vida", abajoIzq, new Vector2(150, 50), new Vector2(104, 50), 44, TextAlignmentOptions.BottomRight, colorTexto);
        Panel(raiz, "FondoBarraVida", abajoIzq, new Vector2(52, 44), new Vector2(AnchoBarraVida, 4), new Color(1f, 1f, 1f, 0.15f));
        barraVidaEstela = Panel(raiz, "EstelaVida", abajoIzq, new Vector2(52, 44), new Vector2(AnchoBarraVida, 4), new Color(1f, 1f, 1f, 0.55f));
        barraVida = Panel(raiz, "BarraVida", abajoIzq, new Vector2(52, 44), new Vector2(AnchoBarraVida, 4), colorTexto);

        // --- Puntos (encima de la vida) ---
        Texto(raiz, "EtiquetaPuntos", abajoIzq, new Vector2(42, 160), new Vector2(300, 24), 16, TextAlignmentOptions.BottomLeft, colorAcento).text = "PUNTOS";
        textoPuntos = Texto(raiz, "Puntos", abajoIzq, new Vector2(42, 116), new Vector2(220, 44), 36, TextAlignmentOptions.BottomLeft, colorTexto);
        textoPuntosCambio = Texto(raiz, "PuntosCambio", abajoIzq, new Vector2(190, 120), new Vector2(200, 36), 26, TextAlignmentOptions.BottomLeft, colorAcento);

        // --- Arma y municion (abajo a la derecha, en cajas) ---
        Vector2 abajoDer = new Vector2(1f, 0f);
        Panel(raiz, "CajaArma", abajoDer, new Vector2(-40, 120), new Vector2(260, 104), colorCaja);
        textoRanuras = Texto(raiz, "Ranuras", abajoDer, new Vector2(-42, 232), new Vector2(300, 26), 18, TextAlignmentOptions.BottomRight, colorAcento);
        textoArma = Texto(raiz, "NombreArma", abajoDer, new Vector2(-56, 126), new Vector2(228, 26), 20, TextAlignmentOptions.BottomRight, colorTexto);
        Panel(raiz, "CajaMunicion", abajoDer, new Vector2(-40, 40), new Vector2(260, 66), colorCaja);
        Texto(raiz, "EtiquetaMunicion", abajoDer, new Vector2(-196, 54), new Vector2(92, 40), 17, TextAlignmentOptions.BottomLeft, colorAcento).text = "MUNICIÓN";
        textoMunicion = Texto(raiz, "Municion", abajoDer, new Vector2(-56, 48), new Vector2(140, 54), 40, TextAlignmentOptions.BottomRight, colorTexto);
        Panel(raiz, "FondoCargador", abajoDer, new Vector2(-52, 44), new Vector2(AnchoBarraCargador, 4), new Color(1f, 1f, 1f, 0.15f));
        barraCargador = Panel(raiz, "BarraCargador", abajoDer, new Vector2(-52, 44), new Vector2(AnchoBarraCargador, 4), colorTexto);

        // --- Ronda: ahora la muestra el HUDCriollo arriba al centro ---
        Vector2 arribaIzq = new Vector2(0f, 1f);
        textoRonda = Texto(raiz, "Ronda", arribaIzq, Vector2.zero, new Vector2(10, 10), 10, TextAlignmentOptions.TopLeft, colorPeligro);
        textoEnemigos = Texto(raiz, "Enemigos", arribaIzq, Vector2.zero, new Vector2(10, 10), 10, TextAlignmentOptions.TopLeft, colorTexto);
        textoRecord = Texto(raiz, "Record", arribaIzq, Vector2.zero, new Vector2(10, 10), 10, TextAlignmentOptions.TopLeft, colorTexto);
        textoRonda.gameObject.SetActive(false);
        textoEnemigos.gameObject.SetActive(false);
        textoRecord.gameObject.SetActive(false);

        // --- Efectos activos (arriba a la derecha) ---
        textoEfectos = Texto(raiz, "Efectos", new Vector2(1f, 1f), new Vector2(-40, -250), new Vector2(500, 120), 22, TextAlignmentOptions.TopRight, colorTexto);

        // --- Centro ---
        Vector2 centro = new Vector2(0.5f, 0.5f);
        textoAnuncio = Texto(raiz, "Anuncio", new Vector2(0.5f, 0.66f), Vector2.zero, new Vector2(1400, 170), 110, TextAlignmentOptions.Center, colorTexto);
        textoSubAnuncio = Texto(raiz, "SubAnuncio", new Vector2(0.5f, 0.66f), new Vector2(0, -100), new Vector2(1200, 60), 34, TextAlignmentOptions.Center, colorAcento);
        textoMensaje = Texto(raiz, "MensajePowerUp", new Vector2(0.5f, 0.78f), Vector2.zero, new Vector2(1200, 70), 40, TextAlignmentOptions.Center, colorTexto);
        textoAvisoRecarga = Texto(raiz, "AvisoRecarga", centro, new Vector2(0, -90), new Vector2(600, 40), 24, TextAlignmentOptions.Center, colorAcento);

        // Mira: 4 rayitas y un punto
        for (int i = 0; i < 4; i++)
        {
            bool vertical = i < 2;
            mira[i] = Panel(raiz, "Mira" + i, centro, Vector2.zero, vertical ? new Vector2(2, 12) : new Vector2(12, 2), new Color(1f, 1f, 1f, 0.9f));
            mira[i].pivot = new Vector2(0.5f, 0.5f);
        }
        RectTransform punto = Panel(raiz, "PuntoMira", centro, Vector2.zero, new Vector2(3, 3), new Color(1f, 1f, 1f, 0.9f));
        punto.pivot = new Vector2(0.5f, 0.5f);
        puntoMira = punto.GetComponent<Image>();

        // Punto rojo de la mira optica (se ve al apuntar con mira)
        RectTransform rojo = Panel(raiz, "PuntoRojo", centro, Vector2.zero, new Vector2(6, 6), new Color(1f, 0.15f, 0.1f, 0f));
        rojo.pivot = new Vector2(0.5f, 0.5f);
        puntoRojo = rojo.GetComponent<Image>();

        // Marcador de impacto: una X de 4 rayitas
        for (int i = 0; i < 4; i++)
        {
            RectTransform r = Panel(raiz, "Impacto" + i, centro, Vector2.zero, new Vector2(12, 2), Color.white);
            r.pivot = new Vector2(0.5f, 0.5f);
            float angulo = 45f + 90f * i;
            Vector2 dir = new Vector2(Mathf.Cos(angulo * Mathf.Deg2Rad), Mathf.Sin(angulo * Mathf.Deg2Rad));
            r.anchoredPosition = dir * 14f;
            r.localRotation = Quaternion.Euler(0f, 0f, angulo);
            marcaImpacto[i] = r.GetComponent<Image>();
            marcaImpacto[i].color = new Color(1f, 1f, 1f, 0f);
        }
    }

    // Imagen de la mira (estilo ACOG): circulo con aro oscuro, franjas negras y reticula
    void CrearVistaMira(Transform raiz)
    {
        GameObject cont = new GameObject("VistaMira", typeof(RectTransform), typeof(CanvasGroup));
        cont.transform.SetParent(raiz, false);
        RectTransform rc = cont.GetComponent<RectTransform>();
        rc.anchorMin = Vector2.zero;
        rc.anchorMax = Vector2.one;
        rc.offsetMin = Vector2.zero;
        rc.offsetMax = Vector2.zero;
        grupoVistaMira = cont.GetComponent<CanvasGroup>();
        grupoVistaMira.alpha = 0f;
        grupoVistaMira.blocksRaycasts = false;

        GameObject circ = new GameObject("Circulo", typeof(RectTransform), typeof(RawImage));
        circ.transform.SetParent(cont.transform, false);
        circuloMira = circ.GetComponent<RectTransform>();
        circuloMira.anchorMin = circuloMira.anchorMax = circuloMira.pivot = new Vector2(0.5f, 0.5f);
        RawImage ri = circ.GetComponent<RawImage>();
        ri.texture = CrearTexturaMira();
        ri.raycastTarget = false;

        franjaIzq = Panel(cont.transform, "FranjaIzq", new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, Color.black);
        franjaDer = Panel(cont.transform, "FranjaDer", new Vector2(1f, 0.5f), Vector2.zero, Vector2.zero, Color.black);

        // Reticula: lineas negras gruesas (escalan con el circulo)
        Color negro = new Color(0f, 0f, 0f, 0.9f);
        Linea(circ.transform, new Vector2(0.06f, 0.4975f), new Vector2(0.44f, 0.5025f), negro);
        Linea(circ.transform, new Vector2(0.56f, 0.4975f), new Vector2(0.94f, 0.5025f), negro);
        Linea(circ.transform, new Vector2(0.4975f, 0.06f), new Vector2(0.5025f, 0.42f), negro);

        // Chevron rojo en el centro
        Color rojo = new Color(1f, 0.2f, 0.12f, 1f);
        for (int i = 0; i < 2; i++)
        {
            RectTransform c = Panel(circ.transform, "Chevron" + i, new Vector2(0.5f, 0.5f), new Vector2(i == 0 ? -9f : 9f, -8f), new Vector2(24f, 3f), rojo);
            c.pivot = new Vector2(0.5f, 0.5f);
            c.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? 40f : -40f);
        }
        RectTransform punta = Panel(circ.transform, "PuntaChevron", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4f, 4f), rojo);
        punta.pivot = new Vector2(0.5f, 0.5f);
    }

    void Linea(Transform padre, Vector2 min, Vector2 max, Color color)
    {
        GameObject obj = new GameObject("Linea", typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(padre, false);
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        Image img = obj.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
    }

    Texture2D CrearTexturaMira()
    {
        const int tam = 512;
        Texture2D tex = new Texture2D(tam, tam, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < tam; y++)
        {
            for (int x = 0; x < tam; x++)
            {
                float dx = (x + 0.5f) / tam * 2f - 1f;
                float dy = (y + 0.5f) / tam * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a;
                if (d < 0.86f) a = 0.18f * Mathf.Pow(d / 0.86f, 4f);          // sombra suave del lente
                else if (d < 0.97f) a = Mathf.Lerp(0.18f, 1f, (d - 0.86f) / 0.11f); // aro del tubo
                else a = 1f;
                tex.SetPixel(x, y, new Color(0f, 0f, 0f, a));
            }
        }
        tex.Apply();
        return tex;
    }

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
        t.outlineWidth = 0.15f;
        t.outlineColor = new Color32(0, 0, 0, 200);
        t.text = "";
        return t;
    }

    Texture2D CrearTexturaVineta()
    {
        const int tam = 128;
        Texture2D tex = new Texture2D(tam, tam, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < tam; y++)
        {
            for (int x = 0; x < tam; x++)
            {
                float dx = (x / (tam - 1f)) * 2f - 1f;
                float dy = (y / (tam - 1f)) * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.414f;
                float a = Mathf.Clamp01((d - 0.45f) / 0.55f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        }
        tex.Apply();
        return tex;
    }

    // ---------------------------------------------------------------
    // Lo llama el GestorRondas cuando una bala del jugador le pega a un enemigo
    // ---------------------------------------------------------------

    // Aviso rojo debajo del centro, por ejemplo "¡CUIDADO! FRANCOTIRADOR"
    public void AvisoAmenaza(string texto)
    {
        avisoAmenaza = texto;
        inicioAmenaza = Time.time;
    }

    public void MarcarImpacto(bool mortal)
    {
        tiempoImpacto = Time.time;
        impactoMortal = mortal;
    }

    void AlDisparar()
    {
        patadaMira = Mathf.Min(patadaMira + 7f, 30f);
    }

    // ---------------------------------------------------------------
    // Actualizar
    // ---------------------------------------------------------------

    void Update()
    {
        if (textoVida == null) return;

        bool escogiendoMejora = (mejoras != null && mejoras.Eligiendo) || TiendaArmas.AlgunaAbierta;

        ActualizarVida();
        ActualizarPuntos();
        ActualizarArma(escogiendoMejora);
        ActualizarRonda();
        ActualizarAnuncio(escogiendoMejora);
        ActualizarPowerUps(escogiendoMejora);
        ActualizarMira(escogiendoMejora);
    }

    void ActualizarVida()
    {
        float proporcion = 1f;
        float actual = 100f;
        if (vidaJugador != null && vidaJugador.MaxHealth > 0f)
        {
            actual = Mathf.Max(0f, vidaJugador.CurrentHealth);
            proporcion = Mathf.Clamp01(actual / vidaJugador.MaxHealth);
        }

        // La estela blanca espera un momento y luego baja
        if (proporcion < estela)
        {
            esperaEstela += Time.deltaTime;
            if (esperaEstela > 0.4f) estela = Mathf.MoveTowards(estela, proporcion, Time.deltaTime * 0.8f);
        }
        else
        {
            estela = proporcion;
            esperaEstela = 0f;
        }

        barraVida.sizeDelta = new Vector2(AnchoBarraVida * proporcion, barraVida.sizeDelta.y);
        barraVidaEstela.sizeDelta = new Vector2(AnchoBarraVida * estela, barraVidaEstela.sizeDelta.y);

        bool critica = proporcion < 0.3f;
        Color c = critica ? colorPeligro : colorTexto;
        barraVida.GetComponent<Image>().color = c;
        textoVida.color = c;
        textoVida.text = Mathf.CeilToInt(actual).ToString();

        // Bordes rojos: destello al recibir dano + latido con poca vida
        destelloDano = Mathf.MoveTowards(destelloDano, 0f, Time.deltaTime * 1.5f);
        float latido = 0f;
        if (proporcion < 0.35f && actual > 0f)
        {
            float fuerza = (0.35f - proporcion) / 0.35f;
            latido = fuerza * (0.45f + 0.15f * Mathf.Sin(Time.time * 6f));
        }
        Color cv = vineta.color;
        cv.a = Mathf.Max(destelloDano, latido);
        vineta.color = cv;
    }

    void ActualizarPuntos()
    {
        textoPuntos.text = Puntos.Total.ToString();

        // "+10" que aparece y se desvanece; si llegan varios seguidos se suman
        if (Puntos.TiempoCambio != ultimoCambioVisto)
        {
            bool reciente = Time.unscaledTime - ultimoCambioVisto < 0.8f && Mathf.Sign(acumuladoCambio) == Mathf.Sign(Puntos.UltimoCambio);
            acumuladoCambio = reciente ? acumuladoCambio + Puntos.UltimoCambio : Puntos.UltimoCambio;
            ultimoCambioVisto = Puntos.TiempoCambio;
        }

        float t = (Time.unscaledTime - ultimoCambioVisto) / 1.2f;
        if (t >= 0f && t < 1f && acumuladoCambio != 0)
        {
            Color c = acumuladoCambio > 0 ? colorAcento : colorPeligro;
            c.a = 1f - t * t;
            textoPuntosCambio.color = c;
            textoPuntosCambio.text = (acumuladoCambio > 0 ? "+" : "") + acumuladoCambio;
        }
        else
        {
            textoPuntosCambio.text = "";
        }
    }

    void ActualizarArma(bool oculto)
    {
        WeaponController activa = armas != null ? armas.GetActiveWeapon() : null;

        // Suscribirse al disparo del arma en la mano (para abrir la mira)
        if (activa != armaSuscrita)
        {
            if (armaSuscrita != null) armaSuscrita.OnShoot -= AlDisparar;
            armaSuscrita = activa;
            if (armaSuscrita != null) armaSuscrita.OnShoot += AlDisparar;
        }

        if (oculto || activa == null)
        {
            textoArma.text = "";
            textoMunicion.text = "";
            textoRanuras.text = "";
            textoAvisoRecarga.text = "";
            barraCargador.sizeDelta = new Vector2(0f, barraCargador.sizeDelta.y);
            return;
        }

        textoArma.text = activa.WeaponName.ToUpper();

        // Ranuras de armas: 1 2 (la activa resaltada)
        string ranuras = "";
        for (int i = 0; i < 9; i++)
        {
            WeaponController enRanura = armas.GetWeaponAtSlotIndex(i);
            if (enRanura == null) continue;
            string color = enRanura == activa ? ColorHex(colorTexto) : "#FFFFFF55";
            ranuras += "<color=" + color + ">" + (i + 1) + "</color>  ";
        }
        textoRanuras.text = ranuras.TrimEnd();

        BrazosAnimados brazos = BrazosAnimados.Activo;
        int cargador;
        int capacidad;
        int reserva = -1;
        bool recargando = false;
        if (brazos != null)
        {
            cargador = brazos.EnCargador;
            capacidad = Mathf.Max(1, brazos.Capacidad);
            reserva = brazos.Reserva;
            recargando = brazos.Recargando;
        }
        else
        {
            capacidad = Mathf.Max(1, Mathf.RoundToInt((float)activa.MaxAmmo));
            cargador = Mathf.RoundToInt(activa.CurrentAmmoRatio * capacidad);
        }

        float proporcion = (float)cargador / capacidad;
        barraCargador.sizeDelta = new Vector2(AnchoBarraCargador * proporcion, barraCargador.sizeDelta.y);

        Color cMun = cargador == 0 ? colorPeligro : colorTexto;
        textoMunicion.color = cMun;
        barraCargador.GetComponent<Image>().color = proporcion <= 0.25f ? colorPeligro : colorTexto;

        string reservaTexto = reserva >= 0
            ? "<size=60%><color=#FFFFFFAA> / " + reserva + "</color></size>"
            : "";
        textoMunicion.text = cargador + reservaTexto;

        // Aviso en el centro
        if (recargando)
        {
            textoAvisoRecarga.color = colorAcento;
            textoAvisoRecarga.text = "RECARGANDO";
        }
        else if (cargador == 0 && reserva == 0)
        {
            textoAvisoRecarga.color = colorPeligro;
            textoAvisoRecarga.text = "SIN MUNICIÓN";
        }
        else if (proporcion <= 0.25f && reserva != 0)
        {
            float parpadeo = 0.55f + 0.45f * Mathf.Sin(Time.time * 8f);
            Color c = colorAcento;
            c.a = parpadeo;
            textoAvisoRecarga.color = c;
            textoAvisoRecarga.text = "RECARGAR  [R]";
        }
        else
        {
            textoAvisoRecarga.text = "";
        }
    }

    void ActualizarRonda()
    {
        if (rondas == null)
        {
            textoRonda.text = "";
            textoEnemigos.text = "";
            textoRecord.text = "";
            return;
        }

        textoRonda.text = rondas.Preparando ? "–" : rondas.RondaActual.ToString();
        textoEnemigos.text = rondas.Preparando ? "" : "ENEMIGOS  " + rondas.EnemigosRestantes;
        textoRecord.text = "RÉCORD  " + rondas.Record;

        if (!rondas.Preparando && rondas.RondaActual != ultimaRonda)
        {
            ultimaRonda = rondas.RondaActual;
            inicioAnuncio = Time.time;
        }
    }

    void ActualizarAnuncio(bool oculto)
    {
        textoAnuncio.transform.localScale = Vector3.one;
        textoSubAnuncio.color = colorAcento;

        if (oculto || rondas == null)
        {
            textoAnuncio.text = "";
            textoSubAnuncio.text = "";
            return;
        }

        if (rondas.Preparando)
        {
            textoAnuncio.color = colorTexto;
            textoAnuncio.text = "PREPÁRATE";
            textoSubAnuncio.text = "DEFIENDE LA POSICIÓN";
            return;
        }

        if (rondas.EnDescanso)
        {
            textoAnuncio.color = colorTexto;
            textoAnuncio.text = "RONDA SUPERADA";
            textoSubAnuncio.text = "SIGUIENTE RONDA EN " + Mathf.CeilToInt(rondas.TiempoRestanteDescanso);
            return;
        }

        float t = (Time.time - inicioAnuncio) / duracionAnuncio;
        if (t >= 0f && t < 1f)
        {
            float alfa = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;
            Color c = colorPeligro;
            c.a = alfa;
            textoAnuncio.color = c;
            textoAnuncio.text = "RONDA " + rondas.RondaActual;
            float escala = Mathf.Lerp(1.3f, 1f, Mathf.Clamp01(t * 4f));
            textoAnuncio.transform.localScale = Vector3.one * escala;
        }
        else
        {
            textoAnuncio.text = "";
        }

        float ta = Time.time - inicioAmenaza;
        if (ta >= 0f && ta < 3.5f)
        {
            Color c = colorPeligro;
            c.a = ta < 2.8f ? (Mathf.Sin(ta * 12f) > -0.3f ? 1f : 0.55f) : 1f - (ta - 2.8f) / 0.7f;
            textoSubAnuncio.color = c;
            textoSubAnuncio.text = avisoAmenaza;
        }
        else
        {
            textoSubAnuncio.text = "";
        }
    }

    void ActualizarPowerUps(bool oculto)
    {
        if (powerUps == null || oculto)
        {
            textoMensaje.text = "";
            textoEfectos.text = "";
            return;
        }

        string mensaje = powerUps.MensajeActual;
        textoMensaje.text = string.IsNullOrEmpty(mensaje) ? "" : mensaje;

        string efectos = "";
        if (powerUps.RestanteDanoDoble > 0f)
        {
            efectos += LineaEfecto("DAÑO DOBLE", powerUps.RestanteDanoDoble,
                GestorPowerUps.ColorDe(TipoPowerUp.DanoDoble), powerUps.duracionEfectos) + "\n";
        }
        if (powerUps.RestanteDisparoRapido > 0f)
        {
            efectos += LineaEfecto("DISPARO RÁPIDO", powerUps.RestanteDisparoRapido,
                GestorPowerUps.ColorDe(TipoPowerUp.DisparoRapido), powerUps.duracionEfectos);
        }
        textoEfectos.text = efectos;
    }

    string LineaEfecto(string nombre, float restante, Color color, float total)
    {
        // Barrita de tiempo hecha con caracteres
        int llenos = Mathf.CeilToInt(Mathf.Clamp01(restante / Mathf.Max(1f, total)) * 10f);
        string barra = new string('|', llenos * 2) + "<color=#FFFFFF33>" + new string('|', (10 - llenos) * 2) + "</color>";
        return "<color=" + ColorHex(color) + ">" + nombre + "</color>  " + Mathf.CeilToInt(restante) + "s\n<size=70%>" + barra + "</size>";
    }

    void ActualizarMira(bool oculto)
    {
        bool apuntando = armas != null && armas.IsAiming;
        bool visible = !oculto && !apuntando && (vidaJugador == null || vidaJugador.CurrentHealth > 0f);

        // Apertura segun movimiento y disparos
        float velocidad = 0f;
        if (jugador != null)
        {
            Vector3 v = jugador.CharacterVelocity;
            v.y = 0f;
            velocidad = v.magnitude;
        }
        patadaMira = Mathf.MoveTowards(patadaMira, 0f, Time.deltaTime * 60f);
        float objetivo = 10f + velocidad * 1.6f + patadaMira;
        apertura = Mathf.Lerp(apertura, objetivo, Time.deltaTime * 14f);

        float alfaMira = visible ? 0.9f : 0f;
        Vector2[] direcciones = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
        for (int i = 0; i < 4; i++)
        {
            mira[i].anchoredPosition = direcciones[i] * (apertura + 6f);
            mira[i].GetComponent<Image>().color = new Color(1f, 1f, 1f, alfaMira);
        }
        puntoMira.color = new Color(1f, 1f, 1f, alfaMira);

        // Vista por la mira
        bool vista = !oculto && ArmaAccesorios.Activo != null && ArmaAccesorios.Activo.VistaMira;
        grupoVistaMira.alpha = vista ? 1f : 0f;
        if (vista)
        {
            float alto = raizCanvas.rect.height;
            float ancho = raizCanvas.rect.width;
            float lado = alto;
            circuloMira.sizeDelta = new Vector2(lado, lado);
            float franja = Mathf.Max(0f, (ancho - lado) / 2f + 2f);
            franjaIzq.sizeDelta = new Vector2(franja, alto + 4f);
            franjaDer.sizeDelta = new Vector2(franja, alto + 4f);
        }
        puntoRojo.color = new Color(1f, 0.15f, 0.1f, 0f);

        // Marcador de impacto
        float tImpacto = (Time.time - tiempoImpacto) / 0.25f;
        float alfaImpacto = tImpacto >= 0f && tImpacto < 1f && !oculto ? 1f - tImpacto : 0f;
        Color cImpacto = impactoMortal ? colorPeligro : Color.white;
        cImpacto.a = alfaImpacto;
        foreach (Image img in marcaImpacto) img.color = cImpacto;
    }

    static string ColorHex(Color c)
    {
        return "#" + ColorUtility.ToHtmlStringRGBA(c);
    }
}
