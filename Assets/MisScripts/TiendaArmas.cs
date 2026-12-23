using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Unity.FPS.Gameplay;

// Estacion de armas en el mapa (estilo CoD Zombies): el jugador se acerca,
// presiona E y compra accesorios para sus armas con los puntos que gana.
// Lo pone la herramienta "Herramientas > Crear estacion de armas".
public class TiendaArmas : MonoBehaviour
{
    public static bool AlgunaAbierta { get; private set; }

    [Tooltip("Distancia a la que se puede usar la estacion")]
    public float distancia = 2.5f;

    [Tooltip("Letrero que gira para mirar siempre al jugador")]
    public Transform letrero;

    static readonly TipoAccesorio[] Lista =
    {
        TipoAccesorio.Mira, TipoAccesorio.Laser, TipoAccesorio.Linterna,
        TipoAccesorio.CargadorAmpliado, TipoAccesorio.MunicionPerforante, TipoAccesorio.Compensador
    };

    Transform jugador;
    PlayerWeaponsManager armasJugador;
    bool abierta;
    int armaElegida;
    readonly List<ArmaAccesorios> armas = new List<ArmaAccesorios>();
    readonly List<Rect> botonesArmas = new List<Rect>();
    readonly List<Rect> tarjetas = new List<Rect>();
    Rect botonCerrar;
    string aviso;
    Color colorAviso;
    float finAviso;

    void Start()
    {
        // Unity tiene apagada la recarga de dominio: los datos estaticos sobreviven entre Play y Play
        AlgunaAbierta = false;

        PlayerCharacterController pj = FindAnyObjectByType<PlayerCharacterController>();
        if (pj != null)
        {
            jugador = pj.transform;
            armasJugador = pj.GetComponent<PlayerWeaponsManager>();
        }
    }

    void OnDisable()
    {
        if (abierta) Cerrar();
    }

    bool Cerca => jugador != null && Vector3.Distance(jugador.position, transform.position) <= distancia;

    bool MejorasAbiertas => GestorMejoras.Instancia != null && GestorMejoras.Instancia.Eligiendo;

    void Update()
    {
        // El letrero mira al jugador
        if (letrero != null && jugador != null)
        {
            Vector3 hacia = letrero.position - jugador.position;
            hacia.y = 0f;
            if (hacia.sqrMagnitude > 0.01f) letrero.rotation = Quaternion.LookRotation(hacia);
        }

        Keyboard teclado = Keyboard.current;
        if (teclado == null) return;

        if (!abierta)
        {
            if (Cerca && !MejorasAbiertas && !AlgunaAbierta && Time.timeScale > 0f && teclado.eKey.wasPressedThisFrame)
            {
                Abrir();
            }
        }
        else if (teclado.eKey.wasPressedThisFrame)
        {
            Cerrar();
        }
    }

    void LateUpdate()
    {
        // Mientras la tienda esta abierta, el mouse queda libre
        if (abierta && Cursor.lockState != CursorLockMode.None)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    void Abrir()
    {
        armas.Clear();
        armaElegida = 0;
        if (armasJugador != null)
        {
            WeaponControllerEnMano(out var enMano);
            for (int i = 0; i < 9; i++)
            {
                var w = armasJugador.GetWeaponAtSlotIndex(i);
                if (w == null) continue;
                ArmaAccesorios acc = w.GetComponent<ArmaAccesorios>();
                if (acc == null) continue;
                if (w == enMano) armaElegida = armas.Count;
                armas.Add(acc);
            }
        }

        if (armas.Count == 0)
        {
            Debug.LogWarning("TiendaArmas: ninguna arma del jugador tiene ArmaAccesorios. Usen 'Herramientas > Preparar accesorios en las armas'.");
            return;
        }

        abierta = true;
        AlgunaAbierta = true;
        aviso = null;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void WeaponControllerEnMano(out Unity.FPS.Game.WeaponController enMano)
    {
        enMano = armasJugador != null ? armasJugador.GetActiveWeapon() : null;
    }

    void Cerrar()
    {
        abierta = false;
        AlgunaAbierta = false;
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Comprar(TipoAccesorio tipo)
    {
        ArmaAccesorios arma = armas[armaElegida];
        if (arma.Tiene(tipo)) return;

        int precio = arma.Precio(tipo);
        if (!Puntos.Gastar(precio))
        {
            MostrarAviso("TE FALTAN " + (precio - Puntos.Total) + " PUNTOS", new Color(0.85f, 0.18f, 0.15f));
            return;
        }

        arma.Comprar(tipo);
        MostrarAviso(ArmaAccesorios.Nombre(tipo).ToUpper() + " INSTALADO", new Color(0.80f, 0.70f, 0.45f));
    }

    void MostrarAviso(string texto, Color color)
    {
        aviso = texto;
        colorAviso = color;
        finAviso = Time.unscaledTime + 2f;
    }

    // ---------------------------------------------------------------
    // Interfaz
    // ---------------------------------------------------------------

    void OnGUI()
    {
        Color texto = new Color(0.93f, 0.91f, 0.85f);
        Color acento = new Color(0.80f, 0.70f, 0.45f);
        Color peligro = new Color(0.85f, 0.18f, 0.15f);

        // Aviso para abrir
        if (!abierta)
        {
            if (Cerca && !MejorasAbiertas && Time.timeScale > 0f)
            {
                GUIStyle e = Estilo(24, TextAnchor.MiddleCenter, texto);
                Rect r = new Rect(Screen.width / 2f - 260f, Screen.height * 0.62f, 520f, 50f);
                Fondo(r, new Color(0f, 0f, 0f, 0.55f));
                GUI.Label(r, "<color=#CCB373>[E]</color>  ARMERÍA  ·  ACCESORIOS", e);
            }
            return;
        }

        // Fondo
        Fondo(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.82f));

        float ancho = Mathf.Min(1180f, Screen.width - 80f);
        float x0 = (Screen.width - ancho) / 2f;
        float y = Screen.height * 0.10f;

        GUI.Label(new Rect(x0, y, ancho, 60f), "ARMERÍA", Estilo(46, TextAnchor.MiddleLeft, texto));
        GUI.Label(new Rect(x0, y, ancho, 60f), "PUNTOS  <color=#CCB373>" + Puntos.Total + "</color>", Estilo(28, TextAnchor.MiddleRight, texto));
        y += 75f;

        // Pestanas de armas
        botonesArmas.Clear();
        float xa = x0;
        for (int i = 0; i < armas.Count; i++)
        {
            string nombre = armas[i].Arma != null ? armas[i].Arma.WeaponName.ToUpper() : "ARMA " + (i + 1);
            Rect r = new Rect(xa, y, 220f, 44f);
            botonesArmas.Add(r);
            bool elegida = i == armaElegida;
            Fondo(r, elegida ? new Color(0.80f, 0.70f, 0.45f, 0.9f) : new Color(1f, 1f, 1f, 0.08f));
            GUI.Label(r, nombre, Estilo(20, TextAnchor.MiddleCenter, elegida ? Color.black : texto));
            xa += 230f;
        }
        y += 64f;

        // Tarjetas de accesorios (3 x 2)
        ArmaAccesorios arma = armas[armaElegida];
        tarjetas.Clear();
        float espacio = 20f;
        float anchoTarjeta = (ancho - espacio * 2f) / 3f;
        float altoTarjeta = 170f;
        Vector2 mouse = Event.current.mousePosition;

        for (int i = 0; i < Lista.Length; i++)
        {
            TipoAccesorio tipo = Lista[i];
            int col = i % 3;
            int fila = i / 3;
            Rect r = new Rect(x0 + col * (anchoTarjeta + espacio), y + fila * (altoTarjeta + espacio), anchoTarjeta, altoTarjeta);
            tarjetas.Add(r);

            bool comprado = arma.Tiene(tipo);
            int precio = arma.Precio(tipo);
            bool alcanza = Puntos.Total >= precio;
            bool encima = r.Contains(mouse) && !comprado;

            Fondo(r, comprado ? new Color(0.80f, 0.70f, 0.45f, 0.18f)
                              : encima ? new Color(1f, 1f, 1f, 0.16f) : new Color(1f, 1f, 1f, 0.07f));
            Fondo(new Rect(r.x, r.y, 4f, r.height), comprado ? acento : alcanza ? texto : new Color(1f, 1f, 1f, 0.25f));

            GUI.Label(new Rect(r.x + 20f, r.y + 16f, r.width - 40f, 32f), ArmaAccesorios.Nombre(tipo).ToUpper(), Estilo(22, TextAnchor.UpperLeft, texto));

            GUIStyle desc = Estilo(16, TextAnchor.UpperLeft, new Color(1f, 1f, 1f, 0.7f));
            desc.fontStyle = FontStyle.Normal;
            desc.wordWrap = true;
            GUI.Label(new Rect(r.x + 20f, r.y + 54f, r.width - 40f, 60f), ArmaAccesorios.Descripcion(tipo), desc);

            string estado;
            Color cEstado;
            if (comprado) { estado = "INSTALADO"; cEstado = acento; }
            else if (alcanza) { estado = "COMPRAR  ·  " + precio; cEstado = texto; }
            else { estado = "FALTAN PUNTOS  ·  " + precio; cEstado = peligro; }
            GUI.Label(new Rect(r.x + 20f, r.y + r.height - 44f, r.width - 40f, 30f), estado, Estilo(18, TextAnchor.MiddleLeft, cEstado));
        }
        y += altoTarjeta * 2f + espacio + 30f;

        // Aviso de compra
        if (!string.IsNullOrEmpty(aviso) && Time.unscaledTime < finAviso)
        {
            GUI.Label(new Rect(x0, y, ancho, 36f), aviso, Estilo(22, TextAnchor.MiddleLeft, colorAviso));
        }

        // Boton cerrar
        botonCerrar = new Rect(x0 + ancho - 220f, y, 220f, 44f);
        Fondo(botonCerrar, botonCerrar.Contains(mouse) ? new Color(1f, 1f, 1f, 0.2f) : new Color(1f, 1f, 1f, 0.08f));
        GUI.Label(botonCerrar, "CERRAR  [E]", Estilo(20, TextAnchor.MiddleCenter, texto));

        // Clics
        Event ev = Event.current;
        if (ev.type == EventType.MouseDown)
        {
            if (botonCerrar.Contains(ev.mousePosition))
            {
                ev.Use();
                Cerrar();
                return;
            }
            for (int i = 0; i < botonesArmas.Count; i++)
            {
                if (botonesArmas[i].Contains(ev.mousePosition))
                {
                    ev.Use();
                    armaElegida = i;
                    return;
                }
            }
            for (int i = 0; i < tarjetas.Count; i++)
            {
                if (tarjetas[i].Contains(ev.mousePosition))
                {
                    ev.Use();
                    Comprar(Lista[i]);
                    return;
                }
            }
        }
    }

    static GUIStyle Estilo(int tamano, TextAnchor alineacion, Color color)
    {
        GUIStyle s = new GUIStyle(GUI.skin.label);
        s.fontSize = tamano;
        s.fontStyle = FontStyle.Bold;
        s.alignment = alineacion;
        s.richText = true;
        s.normal.textColor = color;
        return s;
    }

    static void Fondo(Rect r, Color color)
    {
        Color antes = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = antes;
    }
}
