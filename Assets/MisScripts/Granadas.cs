using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;
using Unity.FPS.Gameplay;

// Granadas criollas del jugador:
//   G = lanzar la que esta escogida      T = cambiar de tipo
// Se empieza con 2 granadas, 1 tote y 1 molotov. Cada ronda nueva da +1 granada,
// y el power-up de municion maxima las llena todas.
// Lo agrega solo el GestorRondas al jugador.
public class Granadas : MonoBehaviour
{
    public static Granadas Instancia { get; private set; }

    public GameObject vfxExplosion;
    public AudioClip sonidoExplosion;
    public float fuerzaLanzamiento = 17f;
    [Tooltip("Segundos desde que se saca la granada hasta que explota (se puede cocinar aguantando la G)")]
    public float mechaGranada = 3.2f;
    public float mechaTote = 3f;

    public int[] cantidad = { 2, 1, 1 };
    public int[] maximo = { 4, 3, 2 };
    public TipoGranada Escogida { get; private set; } = TipoGranada.Granada;

    static readonly string[] nombres = { "GRANADA", "TOTE", "MOLOTOV" };

    PlayerCharacterController pj;
    CharacterController cc;
    Camera cam;
    TextMeshProUGUI texto;
    float proximo;
    AudioSource fuente;
    AudioClip sLanzar;

    void Awake()
    {
        Instancia = this;
    }

    void OnDestroy()
    {
        if (Instancia == this) Instancia = null;
    }

    void Start()
    {
        pj = GetComponent<PlayerCharacterController>();
        cc = GetComponent<CharacterController>();
        cam = pj != null ? pj.PlayerCamera : Camera.main;
        fuente = gameObject.AddComponent<AudioSource>();
        fuente.playOnAwake = false;
        fuente.spatialBlend = 0f;
        const int hz = 44100;
        int n = hz / 5;
        float[] d = new float[n];
        float f = 0f;
        for (int i = 0; i < n; i++) { f = Mathf.Lerp(f, Random.value * 2f - 1f, 0.2f); d[i] = f * 0.4f * Mathf.Sin(Mathf.PI * i / n); }
        sLanzar = AudioClip.Create("Lanzar", n, 1, hz, false);
        sLanzar.SetData(d, 0);
        CrearHUD();
        ActualizarHUD();
    }

    public void SumarRonda()
    {
        cantidad[0] = Mathf.Min(maximo[0], cantidad[0] + 1);
        ActualizarHUD();
    }

    public void RecargarTodo()
    {
        for (int i = 0; i < cantidad.Length; i++) cantidad[i] = maximo[i];
        ActualizarHUD();
    }

    void Update()
    {
        if (pj == null || pj.IsDead || Keyboard.current == null) return;
        if (TiendaArmas.AlgunaAbierta || Time.timeScale < 0.01f) return;

        if (Keyboard.current.tKey.wasPressedThisFrame)
        {
            // Pasar al siguiente tipo (prefiriendo los que tengan)
            for (int i = 1; i <= 3; i++)
            {
                TipoGranada sig = (TipoGranada)(((int)Escogida + i) % 3);
                if (cantidad[(int)sig] > 0 || i == 3) { Escogida = sig; break; }
            }
            ActualizarHUD();
        }

        if (Keyboard.current.gKey.wasPressedThisFrame && Time.time >= proximo)
        {
            if (cantidad[(int)Escogida] <= 0)
            {
                // Si no hay de la escogida, lanzar la que haya
                for (int i = 0; i < 3; i++) if (cantidad[i] > 0) { Escogida = (TipoGranada)i; break; }
            }
            if (cantidad[(int)Escogida] > 0)
            {
                BrazosProcedurales brazos = BrazosProcedurales.Instancia;
                if (brazos == null) Lanzar(null);
                else if (!brazos.Ocupado) StartCoroutine(AnimarLanzamiento(brazos));
            }
            ActualizarHUD();
        }
    }

    // Poses (respecto a la camara): x derecha, y arriba, z al frente
    static readonly BrazosProcedurales.Pose dFuera = new BrazosProcedurales.Pose(0.3f, -0.62f, 0.22f, 20f, 0f, 0f);
    static readonly BrazosProcedurales.Pose dSostener = new BrazosProcedurales.Pose(0.27f, -0.22f, 0.34f, -25f, 0f, -5f);
    static readonly BrazosProcedurales.Pose dAtras = new BrazosProcedurales.Pose(0.33f, 0.03f, 0.12f, -70f, 25f, -25f);
    static readonly BrazosProcedurales.Pose dAdelante = new BrazosProcedurales.Pose(0.12f, -0.08f, 0.42f, 10f, -10f, 10f);
    static readonly BrazosProcedurales.Pose dFinal = new BrazosProcedurales.Pose(-0.02f, -0.42f, 0.36f, 35f, -20f, 15f);
    static readonly BrazosProcedurales.Pose iFuera = new BrazosProcedurales.Pose(-0.3f, -0.62f, 0.22f, 20f, 0f, 0f);
    static readonly BrazosProcedurales.Pose iApuntar = new BrazosProcedurales.Pose(-0.16f, -0.13f, 0.44f, -15f, 15f, 5f);

    // Sacar la granada, echar el brazo para atras y lanzarla
    IEnumerator AnimarLanzamiento(BrazosProcedurales brazos)
    {
        if (!brazos.Empezar(true, true)) yield break;
        proximo = Time.time + 10f;   // hasta que termine
        TipoGranada tipo = Escogida;
        cantidad[(int)tipo]--;
        ActualizarHUD();

        Transform mano = brazos.ManoDerecha;
        Transform izq = brazos.ManoIzquierda;
        GameObject enMano = CrearObjeto(tipo);
        Destroy(enMano.GetComponent<Collider>());
        enMano.transform.SetParent(brazos.AgarreDerecho, false);
        enMano.transform.localPosition = tipo == TipoGranada.Molotov ? new Vector3(0f, 0f, -0.15f) : Vector3.zero;
        enMano.transform.localRotation = tipo == TipoGranada.Molotov ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
        brazos.PonerCapa(enMano.transform);
        if (tipo == TipoGranada.Tote) GranadaLanzada.Chispas(enMano.transform, 30f, new Color(1f, 0.85f, 0.3f), 0.04f, 0.25f).transform.localPosition = new Vector3(0f, 0.08f, 0f);

        // La mecha arranca al sacarla (granada y tote): si se aguanta mucho, explota en la mano
        float mechaTotal = tipo == TipoGranada.Granada ? mechaGranada : tipo == TipoGranada.Tote ? mechaTote : -1f;
        float inicio = Time.time;
        bool cocinando = mechaTotal > 0f;

        // 1) Sacarla y echar el brazo para atras
        float t0 = Time.time;
        while (Time.time - t0 < 0.36f)
        {
            if (pj != null && pj.IsDead) break;
            float t = Time.time - t0;
            Quaternion giroIzq = brazos.GiroNatural(false);
            if (t < 0.14f)
            {
                BrazosProcedurales.Aplicar(mano, dFuera, dSostener, BrazosProcedurales.Rapido(t / 0.14f));
                izq.localPosition = iFuera.pos; izq.localRotation = giroIzq;
            }
            else
            {
                float k = BrazosProcedurales.Suave((t - 0.14f) / 0.22f);
                BrazosProcedurales.Aplicar(mano, dSostener, dAtras, k);
                izq.localPosition = Vector3.LerpUnclamped(iFuera.pos, iApuntar.pos, k); izq.localRotation = giroIzq;   // la otra mano apunta
            }
            if (cocinando) MostrarMecha(mechaTotal - (Time.time - inicio));
            yield return null;
        }

        // 2) Aguantarla atras mientras se tenga la G oprimida
        bool explotoEnMano = false;
        float tAguante = 0f;
        while (Keyboard.current != null && Keyboard.current.gKey.isPressed && (pj == null || !pj.IsDead))
        {
            tAguante += Time.deltaTime;
            float respira = Mathf.Sin(tAguante * 5f);
            mano.localPosition = dAtras.pos + new Vector3(0f, respira * 0.006f, respira * 0.004f);
            mano.localRotation = Quaternion.Euler(dAtras.giro);
            izq.localPosition = iApuntar.pos + new Vector3(0f, -respira * 0.004f, 0f);
            izq.localRotation = brazos.GiroNatural(false);
            if (cocinando)
            {
                float queda = mechaTotal - (Time.time - inicio);
                MostrarMecha(queda);
                if (queda <= 0f) { explotoEnMano = true; break; }
            }
            yield return null;
        }

        bool solto = false;
        if (explotoEnMano)
        {
            // Por aguantarla demasiado
            Vector3 desde = enMano.transform.position;
            Destroy(enMano);
            Lanzar(desde, tipo, 0f, 0f);
            solto = true;
        }
        else if (pj == null || !pj.IsDead)
        {
            // 3) Lanzar y terminar el movimiento
            const float duracion = 0.36f;
            t0 = Time.time;
            while (Time.time - t0 < duracion)
            {
                if (pj != null && pj.IsDead) break;
                float t = Time.time - t0;
                Quaternion giroIzq = brazos.GiroNatural(false);
                if (t < 0.1f)
                {
                    float k = t / 0.1f;
                    BrazosProcedurales.Aplicar(mano, dAtras, dAdelante, k * k);
                    izq.localPosition = Vector3.LerpUnclamped(iApuntar.pos, iFuera.pos, BrazosProcedurales.Suave(k)); izq.localRotation = giroIzq;
                    if (!solto && k >= 0.6f)
                    {
                        solto = true;
                        Vector3 desde = enMano.transform.position;
                        Destroy(enMano);
                        Lanzar(desde, tipo, 1f, cocinando ? Mathf.Max(0.05f, mechaTotal - (Time.time - inicio)) : -1f);
                    }
                }
                else
                {
                    float k = BrazosProcedurales.Suave((t - 0.1f) / (duracion - 0.1f));
                    if (k < 0.5f) BrazosProcedurales.Aplicar(mano, dAdelante, dFinal, k * 2f);
                    else BrazosProcedurales.Aplicar(mano, dFinal, dFuera, (k - 0.5f) * 2f);
                    izq.localPosition = iFuera.pos; izq.localRotation = giroIzq;
                }
                yield return null;
            }
        }

        if (!solto)
        {
            // Si lo mataron con la granada en la mano, se le cae ahi mismo
            Vector3 desde = enMano != null ? enMano.transform.position : cam.transform.position;
            if (enMano != null) Destroy(enMano);
            Lanzar(desde, tipo, 0.15f, cocinando ? Mathf.Max(0.05f, mechaTotal - (Time.time - inicio)) : -1f);
        }
        textoMecha = null;
        ActualizarHUD();
        proximo = Time.time + 0.3f;
        brazos.Terminar();
    }

    string textoMecha;

    void MostrarMecha(float queda)
    {
        queda = Mathf.Max(0f, queda);
        string color = queda < 1f ? "#FF5544" : "#FFDD66";
        textoMecha = "<color=" + color + ">MECHA " + queda.ToString("0.0") + "</color>";
        ActualizarHUD();
    }

    // Sin brazos (por si acaso): lanzar de una
    void Lanzar(Vector3? desdeOpcional)
    {
        proximo = Time.time + 0.6f;
        TipoGranada tipo = Escogida;
        cantidad[(int)tipo]--;
        Vector3 desde = desdeOpcional ?? cam.transform.position + cam.transform.forward * 0.5f + cam.transform.right * 0.2f - Vector3.up * 0.15f;
        Lanzar(desde, tipo);
    }

    void Lanzar(Vector3 origen, TipoGranada tipo, float fuerza = 1f, float mecha = -1f)
    {
        Estadisticas.Granadas++;
        fuente.PlayOneShot(sLanzar, 0.7f);

        GameObject g = CrearObjeto(tipo);
        g.transform.SetPositionAndRotation(origen, Random.rotation);

        Rigidbody rb = g.AddComponent<Rigidbody>();
        rb.mass = 0.4f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.linearVelocity = (cam.transform.forward * fuerzaLanzamiento + Vector3.up * 3f) * fuerza + (cc != null ? cc.velocity * 0.5f : Vector3.zero);
        rb.angularVelocity = Random.insideUnitSphere * 10f;
        Collider col = g.GetComponent<Collider>();
        if (cc != null && col != null) Physics.IgnoreCollision(col, cc);

        GranadaLanzada gl = g.AddComponent<GranadaLanzada>();
        gl.tipo = tipo;
        gl.mecha = mecha;
        gl.lanzador = gameObject;
        gl.vfxExplosion = vfxExplosion;
        gl.sonidoExplosion = sonidoExplosion;
        ActualizarHUD();
    }

    static Material Mat(Color c, float brillo)
    {
        Material m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", brillo);
        return m;
    }

    static GameObject Pieza(PrimitiveType forma, Transform padre, Vector3 pos, Vector3 escala, Material m)
    {
        GameObject p = GameObject.CreatePrimitive(forma);
        Object.Destroy(p.GetComponent<Collider>());
        p.transform.SetParent(padre, false);
        p.transform.localPosition = pos;
        p.transform.localScale = escala;
        p.GetComponent<MeshRenderer>().sharedMaterial = m;
        return p;
    }

    static GameObject CrearObjeto(TipoGranada tipo)
    {
        GameObject raiz = new GameObject(nombres[(int)tipo]);
        SphereCollider sc = raiz.AddComponent<SphereCollider>();
        switch (tipo)
        {
            case TipoGranada.Granada:
                sc.radius = 0.06f;
                Pieza(PrimitiveType.Sphere, raiz.transform, Vector3.zero, Vector3.one * 0.11f, Mat(new Color(0.25f, 0.3f, 0.18f), 0.3f));
                Pieza(PrimitiveType.Cylinder, raiz.transform, new Vector3(0f, 0.06f, 0f), new Vector3(0.03f, 0.015f, 0.03f), Mat(new Color(0.5f, 0.5f, 0.5f), 0.6f));
                break;
            case TipoGranada.Tote:
                sc.radius = 0.04f;
                Pieza(PrimitiveType.Cylinder, raiz.transform, Vector3.zero, new Vector3(0.04f, 0.05f, 0.04f), Mat(new Color(0.85f, 0.1f, 0.1f), 0.2f));
                Pieza(PrimitiveType.Cylinder, raiz.transform, new Vector3(0f, 0.065f, 0f), new Vector3(0.006f, 0.02f, 0.006f), Mat(new Color(0.9f, 0.85f, 0.6f), 0f));
                break;
            default:
                sc.radius = 0.06f;
                Pieza(PrimitiveType.Cylinder, raiz.transform, Vector3.zero, new Vector3(0.08f, 0.1f, 0.08f), Mat(new Color(0.55f, 0.3f, 0.08f), 0.85f));
                Pieza(PrimitiveType.Cylinder, raiz.transform, new Vector3(0f, 0.13f, 0f), new Vector3(0.03f, 0.04f, 0.03f), Mat(new Color(0.55f, 0.3f, 0.08f), 0.85f));
                Pieza(PrimitiveType.Cube, raiz.transform, new Vector3(0f, 0.18f, 0f), new Vector3(0.03f, 0.05f, 0.03f), Mat(new Color(0.9f, 0.88f, 0.8f), 0f));
                break;
        }
        return raiz;
    }

    // ---------------------------------------------------------------
    // HUD: encima de la caja del arma
    // ---------------------------------------------------------------

    void CrearHUD()
    {
        GameObject c = new GameObject("HUD_Granadas", typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = c.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 49;
        CanvasScaler cs = c.GetComponent<CanvasScaler>();
        cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        cs.referenceResolution = new Vector2(1920, 1080);
        cs.matchWidthOrHeight = 0.5f;

        GameObject o = new GameObject("TextoGranadas", typeof(RectTransform));
        o.transform.SetParent(c.transform, false);
        RectTransform rt = o.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);
        rt.anchoredPosition = new Vector2(-42f, 262f);
        rt.sizeDelta = new Vector2(600f, 60f);
        texto = o.AddComponent<TextMeshProUGUI>();
        texto.fontSize = 18;
        texto.fontStyle = FontStyles.Bold;
        texto.alignment = TextAlignmentOptions.BottomRight;
        texto.raycastTarget = false;
        texto.textWrappingMode = TextWrappingModes.NoWrap;
        texto.outlineWidth = 0.18f;
        texto.outlineColor = new Color32(0, 0, 0, 220);
    }

    void ActualizarHUD()
    {
        if (texto == null) return;
        string s = "";
        for (int i = 0; i < 3; i++)
        {
            bool esta = (int)Escogida == i;
            string color = esta ? "#FFFFFF" : "#FFFFFF66";
            if (cantidad[i] == 0) color = esta ? "#FF6655" : "#FF665544";
            s += "<color=" + color + ">" + (esta ? "> " : "") + nombres[i] + " " + cantidad[i] + "</color>   ";
        }
        string ayuda = textoMecha ?? "<color=#FFFFFF88>[G] mantener y soltar   [T] cambiar</color>";
        texto.text = s.TrimEnd() + "\n<size=75%>" + ayuda + "</size>";
    }
}
