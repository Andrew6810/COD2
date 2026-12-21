using System.Collections.Generic;
using UnityEngine;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

public enum TipoMejora
{
    MasVida,
    RecargaRapida,
    MasVelocidad,
    MasMunicion,
    Vampiro,
    PielDura
}

// Cada cierta cantidad de rondas pausa el juego y deja escoger
// 1 de 3 mejoras al azar. Las mejoras duran toda la partida y se
// pueden repetir (subir de nivel).
// Va en el mismo objeto que el GestorRondas.
public class GestorMejoras : MonoBehaviour
{
    public static GestorMejoras Instancia { get; private set; }

    [Tooltip("Cada cuantas rondas se escoge una mejora")]
    public int cadaCuantasRondas = 3;

    [Header("Cuanto da cada mejora por nivel")]
    [Tooltip("Vida maxima extra")]
    public float vidaExtra = 25f;
    [Tooltip("0.3 = la municion se recarga 30% mas rapido")]
    public float aumentoRecarga = 0.3f;
    [Tooltip("0.1 = 10% mas rapido al caminar y correr")]
    public float aumentoVelocidad = 0.1f;
    [Tooltip("0.25 = 25% mas municion")]
    public float aumentoMunicion = 0.25f;
    [Tooltip("Vida que recupera por cada enemigo que mata")]
    public float vidaPorBaja = 5f;
    [Tooltip("0.15 = recibe 15% menos dano")]
    public float reduccionDano = 0.15f;

    readonly Dictionary<TipoMejora, int> niveles = new Dictionary<TipoMejora, int>();
    readonly List<TipoMejora> opciones = new List<TipoMejora>();
    readonly List<Rect> rectangulos = new List<Rect>();
    bool eligiendo;

    PlayerCharacterController jugador;
    PlayerWeaponsManager armas;
    Health vida;

    public bool Eligiendo => eligiendo;

    void Awake()
    {
        Instancia = this;
    }

    void OnDestroy()
    {
        if (Instancia == this) Instancia = null;
        if (eligiendo) Time.timeScale = 1f;
    }

    void Start()
    {
        jugador = FindAnyObjectByType<PlayerCharacterController>();
        if (jugador != null)
        {
            armas = jugador.GetComponent<PlayerWeaponsManager>();
            vida = jugador.GetComponent<Health>();
            if (vida != null) vida.OnDamaged += AlRecibirDano;
        }
    }

    // El GestorRondas llama esto al terminar cada ronda
    public void RondaTerminada(int ronda)
    {
        if (cadaCuantasRondas <= 0 || ronda % cadaCuantasRondas != 0) return;
        if (vida != null && vida.CurrentHealth <= 0f) return;

        PrepararOpciones();
        eligiendo = true;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    // El GestorRondas llama esto cada vez que muere un enemigo
    public void AlMatarEnemigo()
    {
        int nivel = Nivel(TipoMejora.Vampiro);
        if (nivel > 0 && vida != null && vida.CurrentHealth > 0f)
        {
            vida.Heal(vidaPorBaja * nivel);
        }
    }

    void AlRecibirDano(float dano, GameObject fuente)
    {
        // Piel dura: devuelve una parte del dano recibido
        int nivel = Nivel(TipoMejora.PielDura);
        if (nivel > 0 && vida != null && vida.CurrentHealth > 0f)
        {
            float proporcion = Mathf.Min(reduccionDano * nivel, 0.6f);
            vida.Heal(dano * proporcion);
        }
    }

    void PrepararOpciones()
    {
        List<TipoMejora> todas = new List<TipoMejora>((TipoMejora[])System.Enum.GetValues(typeof(TipoMejora)));
        opciones.Clear();
        for (int i = 0; i < 3 && todas.Count > 0; i++)
        {
            int k = Random.Range(0, todas.Count);
            opciones.Add(todas[k]);
            todas.RemoveAt(k);
        }
    }

    void Elegir(TipoMejora mejora)
    {
        if (!eligiendo) return;

        Aplicar(mejora);
        niveles[mejora] = Nivel(mejora) + 1;

        eligiendo = false;
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    int Nivel(TipoMejora mejora)
    {
        return niveles.TryGetValue(mejora, out int n) ? n : 0;
    }

    void Aplicar(TipoMejora mejora)
    {
        switch (mejora)
        {
            case TipoMejora.MasVida:
                if (vida != null)
                {
                    vida.MaxHealth += vidaExtra;
                    vida.Heal(vidaExtra);
                }
                break;

            case TipoMejora.RecargaRapida:
                ParaCadaArma(arma =>
                {
                    arma.AmmoReloadRate *= 1f + aumentoRecarga;
                    arma.AmmoReloadDelay *= 1f - aumentoRecarga * 0.5f;
                });
                break;

            case TipoMejora.MasVelocidad:
                if (jugador != null) jugador.MaxSpeedOnGround *= 1f + aumentoVelocidad;
                break;

            case TipoMejora.MasMunicion:
                ParaCadaArma(arma =>
                {
                    arma.MaxAmmo = arma.MaxAmmo + Mathf.CeilToInt(arma.MaxAmmo * aumentoMunicion);
                    arma.UseAmmo(-arma.MaxAmmo);
                });
                break;

            // Vampiro y Piel dura funcionan solos segun su nivel
            case TipoMejora.Vampiro:
            case TipoMejora.PielDura:
                break;
        }
    }

    void ParaCadaArma(System.Action<WeaponController> accion)
    {
        if (armas == null) return;
        for (int i = 0; i < 9; i++)
        {
            WeaponController arma = armas.GetWeaponAtSlotIndex(i);
            if (arma != null) accion(arma);
        }
    }

    static string Nombre(TipoMejora mejora)
    {
        switch (mejora)
        {
            case TipoMejora.MasVida:       return "Más vida";
            case TipoMejora.RecargaRapida: return "Recarga rápida";
            case TipoMejora.MasVelocidad:  return "Piernas ligeras";
            case TipoMejora.MasMunicion:   return "Más munición";
            case TipoMejora.Vampiro:       return "Vampiro";
            default:                       return "Piel dura";
        }
    }

    string Descripcion(TipoMejora mejora)
    {
        switch (mejora)
        {
            case TipoMejora.MasVida:       return "+" + vidaExtra + " de vida máxima";
            case TipoMejora.RecargaRapida: return "La munición se recarga " + Mathf.RoundToInt(aumentoRecarga * 100) + "% más rápido";
            case TipoMejora.MasVelocidad:  return "Te mueves " + Mathf.RoundToInt(aumentoVelocidad * 100) + "% más rápido";
            case TipoMejora.MasMunicion:   return Mathf.RoundToInt(aumentoMunicion * 100) + "% más munición en todas las armas";
            case TipoMejora.Vampiro:       return "Recuperas " + vidaPorBaja + " de vida por cada enemigo que matas";
            default:                       return "Recibes " + Mathf.RoundToInt(reduccionDano * 100) + "% menos daño";
        }
    }

    void LateUpdate()
    {
        // Mientras se escoge, mantener el mouse libre aunque otro script lo intente bloquear
        if (eligiendo && Cursor.lockState != CursorLockMode.None)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    void OnGUI()
    {
        if (!eligiendo) return;

        // Fondo oscuro
        GUI.color = new Color(0f, 0f, 0f, 0.8f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUIStyle titulo = new GUIStyle(GUI.skin.label);
        titulo.fontSize = 42;
        titulo.fontStyle = FontStyle.Bold;
        titulo.alignment = TextAnchor.MiddleCenter;
        titulo.normal.textColor = Color.white;
        GUI.Label(new Rect(0, Screen.height * 0.18f, Screen.width, 60), "ESCOGE UNA MEJORA", titulo);

        // Tarjetas
        float ancho = 320f;
        float alto = 230f;
        float espacio = 40f;
        float totalAncho = opciones.Count * ancho + (opciones.Count - 1) * espacio;
        float x = (Screen.width - totalAncho) / 2f;
        float y = Screen.height * 0.35f;

        GUIStyle tarjeta = new GUIStyle(GUI.skin.box);
        tarjeta.fontSize = 20;
        tarjeta.wordWrap = true;
        tarjeta.alignment = TextAnchor.MiddleCenter;
        tarjeta.padding = new RectOffset(20, 20, 20, 20);
        tarjeta.normal.textColor = Color.white;

        rectangulos.Clear();
        Vector2 mouse = Event.current.mousePosition;

        for (int i = 0; i < opciones.Count; i++)
        {
            Rect r = new Rect(x + i * (ancho + espacio), y, ancho, alto);
            rectangulos.Add(r);

            bool encima = r.Contains(mouse);
            GUI.color = encima ? new Color(1f, 0.85f, 0.4f) : Color.white;

            TipoMejora m = opciones[i];
            string texto = "[" + (i + 1) + "]\n\n" + Nombre(m).ToUpper() + "\n\n" + Descripcion(m) +
                           "\n\nNivel actual: " + Nivel(m);
            GUI.Box(r, texto, tarjeta);
        }
        GUI.color = Color.white;

        GUIStyle ayuda = new GUIStyle(GUI.skin.label);
        ayuda.fontSize = 18;
        ayuda.alignment = TextAnchor.MiddleCenter;
        ayuda.normal.textColor = new Color(0.8f, 0.8f, 0.8f);
        GUI.Label(new Rect(0, y + alto + 30f, Screen.width, 30), "Haz clic en una mejora o presiona 1, 2 o 3", ayuda);

        // Clic o teclas 1, 2, 3
        Event e = Event.current;
        if (e.type == EventType.MouseDown)
        {
            for (int i = 0; i < rectangulos.Count; i++)
            {
                if (rectangulos[i].Contains(e.mousePosition))
                {
                    e.Use();
                    Elegir(opciones[i]);
                    return;
                }
            }
        }
        else if (e.type == EventType.KeyDown)
        {
            int indice = -1;
            if (e.keyCode == KeyCode.Alpha1 || e.keyCode == KeyCode.Keypad1) indice = 0;
            if (e.keyCode == KeyCode.Alpha2 || e.keyCode == KeyCode.Keypad2) indice = 1;
            if (e.keyCode == KeyCode.Alpha3 || e.keyCode == KeyCode.Keypad3) indice = 2;

            if (indice >= 0 && indice < opciones.Count)
            {
                e.Use();
                Elegir(opciones[indice]);
            }
        }
    }
}
