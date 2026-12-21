using UnityEngine;
using UnityEngine.UI;
using TMPro;

// HUD del juego por rondas. Arma toda la interfaz por codigo,
// asi que no hay que crear nada a mano en Unity.
// El GestorRondas lo agrega solo si no esta.
public class HUDRondas : MonoBehaviour
{
    [Header("Colores")]
    public Color colorTexto = new Color(0.93f, 0.87f, 0.70f);   // beige militar
    public Color colorAnuncio = new Color(0.85f, 0.20f, 0.15f); // rojo
    public Color colorPanel = new Color(0f, 0f, 0f, 0.45f);

    [Header("Anuncio de ronda")]
    public float duracionAnuncio = 2.5f;

    GestorRondas rondas;
    GestorPowerUps powerUps;
    GestorMejoras mejoras;

    TextMeshProUGUI textoRonda;
    TextMeshProUGUI textoEnemigos;
    TextMeshProUGUI textoRecord;
    TextMeshProUGUI textoAnuncio;
    TextMeshProUGUI textoSubAnuncio;
    TextMeshProUGUI textoEfectos;
    TextMeshProUGUI textoMensaje;
    GameObject panelRonda;

    int ultimaRonda;
    float inicioAnuncio = -100f;

    void Start()
    {
        rondas = GetComponent<GestorRondas>();
        if (rondas == null) rondas = FindAnyObjectByType<GestorRondas>();
        powerUps = FindAnyObjectByType<GestorPowerUps>();
        mejoras = FindAnyObjectByType<GestorMejoras>();

        CrearInterfaz();
    }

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

        // Panel de arriba en el centro: ronda y enemigos
        panelRonda = CrearPanel(raiz, "PanelRonda", new Vector2(0.5f, 1f), new Vector2(0, -15), new Vector2(380, 120));
        textoRonda = CrearTexto(panelRonda.transform, "Ronda", new Vector2(0.5f, 1f), new Vector2(0, -10), new Vector2(380, 70), 58, TextAlignmentOptions.Center);
        textoEnemigos = CrearTexto(panelRonda.transform, "Enemigos", new Vector2(0.5f, 0f), new Vector2(0, 12), new Vector2(380, 36), 26, TextAlignmentOptions.Center);

        // Record arriba a la derecha
        textoRecord = CrearTexto(raiz, "Record", new Vector2(1f, 1f), new Vector2(-30, -30), new Vector2(420, 36), 24, TextAlignmentOptions.TopRight);

        // Anuncio grande en el centro
        textoAnuncio = CrearTexto(raiz, "Anuncio", new Vector2(0.5f, 0.62f), Vector2.zero, new Vector2(1400, 170), 120, TextAlignmentOptions.Center);
        textoSubAnuncio = CrearTexto(raiz, "SubAnuncio", new Vector2(0.5f, 0.62f), new Vector2(0, -110), new Vector2(1200, 60), 38, TextAlignmentOptions.Center);

        // Mensaje de power-up recogido
        textoMensaje = CrearTexto(raiz, "MensajePowerUp", new Vector2(0.5f, 0.78f), Vector2.zero, new Vector2(1200, 80), 52, TextAlignmentOptions.Center);

        // Efectos activos a la derecha
        textoEfectos = CrearTexto(raiz, "Efectos", new Vector2(1f, 0.55f), new Vector2(-30, 0), new Vector2(460, 140), 28, TextAlignmentOptions.Right);
    }

    GameObject CrearPanel(Transform padre, string nombre, Vector2 ancla, Vector2 posicion, Vector2 tamano)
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
        img.color = colorPanel;
        img.raycastTarget = false;
        return obj;
    }

    TextMeshProUGUI CrearTexto(Transform padre, string nombre, Vector2 ancla, Vector2 posicion, Vector2 tamano,
                               float tamanoLetra, TextAlignmentOptions alineacion)
    {
        GameObject obj = new GameObject(nombre, typeof(RectTransform));
        obj.transform.SetParent(padre, false);
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = ancla;
        rt.anchorMax = ancla;
        rt.pivot = new Vector2(ancla.x, 0.5f);
        if (ancla.y >= 1f || ancla.y <= 0f) rt.pivot = ancla;
        rt.anchoredPosition = posicion;
        rt.sizeDelta = tamano;

        TextMeshProUGUI t = obj.AddComponent<TextMeshProUGUI>();
        t.fontSize = tamanoLetra;
        t.alignment = alineacion;
        t.fontStyle = FontStyles.Bold;
        t.color = colorTexto;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.richText = true;
        t.outlineWidth = 0.2f;
        t.outlineColor = new Color32(0, 0, 0, 255);
        t.text = "";
        return t;
    }

    void Update()
    {
        if (rondas == null || textoRonda == null) return;

        bool escogiendoMejora = mejoras != null && mejoras.Eligiendo;

        // Panel de arriba
        panelRonda.SetActive(!rondas.Preparando);
        textoRonda.text = "RONDA " + rondas.RondaActual;
        textoEnemigos.text = "ENEMIGOS: " + rondas.EnemigosRestantes;
        textoRecord.text = "RÉCORD: RONDA " + rondas.Record;

        // Detectar que empezo una ronda nueva
        if (!rondas.Preparando && rondas.RondaActual != ultimaRonda)
        {
            ultimaRonda = rondas.RondaActual;
            inicioAnuncio = Time.time;
        }

        ActualizarAnuncio(escogiendoMejora);
        ActualizarPowerUps(escogiendoMejora);
    }

    void ActualizarAnuncio(bool oculto)
    {
        textoAnuncio.transform.localScale = Vector3.one;

        if (oculto)
        {
            textoAnuncio.text = "";
            textoSubAnuncio.text = "";
            return;
        }

        if (rondas.Preparando)
        {
            textoAnuncio.color = colorTexto;
            textoAnuncio.text = "PREPÁRATE";
            textoSubAnuncio.text = "Defiende la posición";
            return;
        }

        if (rondas.EnDescanso)
        {
            textoAnuncio.color = colorTexto;
            textoAnuncio.text = "RONDA SUPERADA";
            textoSubAnuncio.text = "Siguiente ronda en " + Mathf.CeilToInt(rondas.TiempoRestanteDescanso);
            return;
        }

        // Anuncio "RONDA X" que aparece grande y se desvanece
        float t = (Time.time - inicioAnuncio) / duracionAnuncio;
        if (t >= 0f && t < 1f)
        {
            float alfa = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;
            Color c = colorAnuncio;
            c.a = alfa;
            textoAnuncio.color = c;
            textoAnuncio.text = "RONDA " + rondas.RondaActual;
            float escala = Mathf.Lerp(1.4f, 1f, Mathf.Clamp01(t * 4f));
            textoAnuncio.transform.localScale = Vector3.one * escala;
        }
        else
        {
            textoAnuncio.text = "";
        }
        textoSubAnuncio.text = "";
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
            efectos += "<color=#" + ColorUtility.ToHtmlStringRGB(GestorPowerUps.ColorDe(TipoPowerUp.DanoDoble)) + ">DAÑO DOBLE  " +
                       Mathf.CeilToInt(powerUps.RestanteDanoDoble) + "s</color>\n";
        }
        if (powerUps.RestanteDisparoRapido > 0f)
        {
            efectos += "<color=#" + ColorUtility.ToHtmlStringRGB(GestorPowerUps.ColorDe(TipoPowerUp.DisparoRapido)) + ">DISPARO RÁPIDO  " +
                       Mathf.CeilToInt(powerUps.RestanteDisparoRapido) + "s</color>";
        }
        textoEfectos.text = efectos;
    }
}
