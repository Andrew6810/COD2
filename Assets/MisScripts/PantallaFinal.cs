using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

// Pantalla al morir: ronda alcanzada, puntos, bajas, tiros a la cabeza, precision...
// con records guardados y botones para jugar de nuevo o salir.
// Reemplaza la escena de "perdiste" de la plantilla. La agrega sola el GestorRondas.
public class PantallaFinal : MonoBehaviour
{
    GestorRondas rondas;
    bool mostrada;

    void Start()
    {
        rondas = GetComponent<GestorRondas>();
        PlayerCharacterController pj = FindAnyObjectByType<PlayerCharacterController>();
        Health h = pj != null ? pj.GetComponent<Health>() : null;
        if (h != null) h.OnDie += AlMorirJugador;
    }

    bool lista;

    void Update()
    {
        if (!lista) return;
        // Que el mouse siga libre para poder darle a los botones
        if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
        if (!Cursor.visible) Cursor.visible = true;
        // Atajos: ENTER o R = jugar de nuevo
        var k = UnityEngine.InputSystem.Keyboard.current;
        if (k != null && (k.enterKey.wasPressedThisFrame || k.rKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame))
        {
            lista = false;
            JugarDeNuevo();
        }
    }

    void AlMorirJugador()
    {
        if (mostrada) return;
        mostrada = true;

        // Que la plantilla no cargue su escena de "perdiste"
        GameFlowManager flujo = FindAnyObjectByType<GameFlowManager>();
        if (flujo != null) flujo.enabled = false;

        StartCoroutine(Mostrar());
    }

    IEnumerator Mostrar()
    {
        // Un momento en camara lenta viendo como cae
        Sensaciones.CamaraLenta(0.3f, 1.2f);
        yield return new WaitForSecondsRealtime(1.8f);
        Time.timeScale = 1f;
        Time.fixedDeltaTime = 0.02f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        // El menu de pausa de la plantilla vuelve a bloquear el mouse con cada clic: apagarlo
        foreach (MonoBehaviour mb in FindObjectsByType<MonoBehaviour>())
            if (mb != null && mb.GetType().Name == "InGameMenuManager") mb.enabled = false;
        Construir();
        lista = true;
    }

    void Construir()
    {
        int ronda = rondas != null ? rondas.RondaActual : 0;
        int puntos = Puntos.TotalGanado;

        // Records
        bool recordPuntos = puntos > PlayerPrefs.GetInt("RecordPuntos", 0);
        bool recordBajas = Estadisticas.Bajas > PlayerPrefs.GetInt("RecordBajas", 0);
        if (recordPuntos) PlayerPrefs.SetInt("RecordPuntos", puntos);
        if (recordBajas) PlayerPrefs.SetInt("RecordBajas", Estadisticas.Bajas);
        PlayerPrefs.Save();
        int recordRonda = PlayerPrefs.GetInt("RecordRonda", ronda);

        GameObject c = new GameObject("PantallaFinal", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
        Canvas canvas = c.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 200;
        CanvasScaler cs = c.GetComponent<CanvasScaler>();
        cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        cs.referenceResolution = new Vector2(1920, 1080);
        cs.matchWidthOrHeight = 0.5f;
        Transform raiz = c.transform;
        StartCoroutine(Aparecer(c.GetComponent<CanvasGroup>()));

        Panel(raiz, Vector2.zero, new Vector2(4000, 3000), new Color(0.03f, 0.03f, 0.04f, 0.88f));

        Texto(raiz, "TE DERRIBARON", new Vector2(0, 380), 84, new Color(0.9f, 0.2f, 0.18f));
        Texto(raiz, "MONSERRATE AGUANTÓ HASTA LA", new Vector2(0, 300), 26, new Color(1f, 1f, 1f, 0.7f));
        Texto(raiz, "RONDA " + ronda, new Vector2(0, 225), 96, Color.white);
        if (ronda >= recordRonda && ronda > 0) Texto(raiz, "¡NUEVO RÉCORD!", new Vector2(0, 160), 28, new Color(1f, 0.82f, 0.2f));

        // Tabla de estadisticas en dos columnas
        string[,] filas =
        {
            { "PUNTOS GANADOS", puntos.ToString("N0") + (recordPuntos ? "  <size=60%><color=#FFD033>RÉCORD</color></size>" : "") },
            { "BAJAS", Estadisticas.Bajas + (recordBajas ? "  <size=60%><color=#FFD033>RÉCORD</color></size>" : "") },
            { "TIROS A LA CABEZA", Estadisticas.BajasCabeza.ToString() },
            { "PRECISIÓN", Mathf.RoundToInt(Estadisticas.Precision * 100f) + "%" },
            { "JEFES DERROTADOS", Estadisticas.Jefes.ToString() },
            { "MEJOR RACHA", Estadisticas.MejorRacha + " bajas" },
            { "DAÑO HECHO", Mathf.RoundToInt(Estadisticas.DanoHecho).ToString("N0") },
            { "TIEMPO", Tiempo(Estadisticas.Duracion) },
        };
        for (int i = 0; i < filas.GetLength(0); i++)
        {
            int col = i % 2, fila = i / 2;
            float x = col == 0 ? -330f : 330f;
            float y = 70f - fila * 72f;
            Panel(raiz, new Vector2(x, y), new Vector2(600, 60), new Color(1f, 1f, 1f, 0.06f));
            Texto(raiz, filas[i, 0], new Vector2(x - 120, y), 22, new Color(0.8f, 0.7f, 0.45f), 330, TextAlignmentOptions.Left);
            Texto(raiz, filas[i, 1], new Vector2(x + 150, y), 30, Color.white, 260, TextAlignmentOptions.Right);
        }

        Texto(raiz, "[ENTER] o [R] para jugar de nuevo", new Vector2(0, -350), 20, new Color(1f, 1f, 1f, 0.5f), 900);
        Boton(raiz, "JUGAR DE NUEVO", new Vector2(-170, -290), new Color(0.75f, 0.17f, 0.14f), () =>
        {
            JugarDeNuevo();
        });
        Boton(raiz, "SALIR", new Vector2(170, -290), new Color(0.2f, 0.2f, 0.22f), () =>
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        });

        Texto(raiz, "RÉCORDS:  ronda " + recordRonda + "   ·   " + PlayerPrefs.GetInt("RecordPuntos", 0).ToString("N0") + " puntos   ·   "
              + PlayerPrefs.GetInt("RecordBajas", 0) + " bajas", new Vector2(0, -390), 22, new Color(1f, 1f, 1f, 0.55f), 1400);
    }

    // Volver a cargar el nivel desde cero
    public static void JugarDeNuevo()
    {
        Time.timeScale = 1f;
        Time.fixedDeltaTime = 0.02f;
        AudioListener.pause = false;
        Scene escena = SceneManager.GetActiveScene();
#if UNITY_EDITOR
        // En el editor se puede cargar aunque la escena no este en Build Settings
        if (escena.buildIndex < 0)
        {
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(escena.path, new LoadSceneParameters(LoadSceneMode.Single));
            return;
        }
#endif
        if (escena.buildIndex >= 0) SceneManager.LoadScene(escena.buildIndex);
        else SceneManager.LoadScene(escena.name);
    }

    IEnumerator Aparecer(CanvasGroup g)
    {
        g.alpha = 0f;
        while (g.alpha < 1f)
        {
            g.alpha += Time.unscaledDeltaTime * 2.5f;
            yield return null;
        }
    }

    static string Tiempo(float s)
    {
        int t = Mathf.FloorToInt(s);
        return (t / 60) + ":" + (t % 60).ToString("00");
    }

    static RectTransform Panel(Transform padre, Vector2 pos, Vector2 tam, Color color)
    {
        GameObject o = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        o.transform.SetParent(padre, false);
        RectTransform rt = o.GetComponent<RectTransform>();
        rt.anchoredPosition = pos;
        rt.sizeDelta = tam;
        Image img = o.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return rt;
    }

    static TextMeshProUGUI Texto(Transform padre, string texto, Vector2 pos, float tam, Color color,
                                 float ancho = 1200, TextAlignmentOptions alineacion = TextAlignmentOptions.Center)
    {
        GameObject o = new GameObject("Texto", typeof(RectTransform));
        o.transform.SetParent(padre, false);
        RectTransform rt = o.GetComponent<RectTransform>();
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(ancho, tam * 1.4f);
        TextMeshProUGUI t = o.AddComponent<TextMeshProUGUI>();
        t.text = texto;
        t.fontSize = tam;
        t.fontStyle = FontStyles.Bold;
        t.alignment = alineacion;
        t.color = color;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }

    static void Boton(Transform padre, string texto, Vector2 pos, Color color, UnityEngine.Events.UnityAction accion)
    {
        GameObject o = new GameObject("Boton_" + texto, typeof(RectTransform), typeof(Image), typeof(Button));
        o.transform.SetParent(padre, false);
        RectTransform rt = o.GetComponent<RectTransform>();
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(300, 70);
        Image img = o.GetComponent<Image>();
        img.color = color;
        Button b = o.GetComponent<Button>();
        ColorBlock cb = b.colors;
        cb.highlightedColor = new Color(1.25f, 1.25f, 1.25f);
        cb.pressedColor = new Color(0.8f, 0.8f, 0.8f);
        b.colors = cb;
        b.onClick.AddListener(accion);
        TextMeshProUGUI t = Texto(o.transform, texto, Vector2.zero, 28, Color.white, 300);
        t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
    }
}
