using System.Collections.Generic;
using UnityEngine;
using Unity.FPS.AI;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

public enum TipoPowerUp
{
    MunicionMaxima,
    Botiquin,
    DanoDoble,
    DisparoRapido,
    Bombardeo,
    Chaleco
}

// Maneja los power-ups: decide cuando cae uno, lo crea en el mapa
// y aplica su efecto cuando el jugador lo recoge.
// Va en el mismo objeto que el GestorRondas.
public class GestorPowerUps : MonoBehaviour
{
    public static GestorPowerUps Instancia { get; private set; }

    // Para que el HUD sepa que mostrar
    public string MensajeActual => Time.time < finMensaje ? mensaje : null;
    public float RestanteDanoDoble => Mathf.Max(0f, finDanoDoble - Time.time);
    public float RestanteDisparoRapido => Mathf.Max(0f, finDisparoRapido - Time.time);

    [Header("Caida de power-ups")]
    [Tooltip("Probabilidad de que un enemigo suelte un power-up al morir (0.15 = 15%)")]
    [Range(0f, 1f)] public float probabilidadCaida = 0.15f;
    [Tooltip("Maximo de power-ups que pueden caer en una misma ronda")]
    public int maxPorRonda = 3;
    [Tooltip("Segundos que dura un power-up en el piso antes de desaparecer")]
    public float tiempoEnElPiso = 20f;

    [Header("Efectos")]
    [Tooltip("Segundos que duran Dano Doble y Disparo Rapido")]
    public float duracionEfectos = 30f;
    public float multiplicadorDano = 2f;
    [Tooltip("0.5 = dispara el doble de rapido")]
    public float multiplicadorCadencia = 0.5f;

    [Header("Que tan seguido sale cada uno (mas alto = mas seguido)")]
    public int pesoMunicion = 30;
    public int pesoBotiquin = 25;
    public int pesoDanoDoble = 20;
    public int pesoDisparoRapido = 15;
    public int pesoBombardeo = 10;
    public int pesoChaleco = 20;

    GestorRondas gestorRondas;
    PlayerWeaponsManager armasJugador;
    Health vidaJugador;

    int rondaContada = -1;
    int soltadosEstaRonda;

    float finDanoDoble;
    float finDisparoRapido;
    bool disparoRapidoAplicado;
    float proximaRevision;

    readonly Dictionary<WeaponController, float> cadenciaOriginal = new Dictionary<WeaponController, float>();
    readonly Dictionary<Damageable, float> multiplicadorOriginal = new Dictionary<Damageable, float>();

    string mensaje;
    float finMensaje;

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
        gestorRondas = FindAnyObjectByType<GestorRondas>();
        PlayerCharacterController pj = FindAnyObjectByType<PlayerCharacterController>();
        if (pj != null)
        {
            armasJugador = pj.GetComponent<PlayerWeaponsManager>();
            vidaJugador = pj.GetComponent<Health>();
        }
    }

    // El GestorRondas llama esto cada vez que muere un enemigo
    public void IntentarSoltar(Vector3 posicion)
    {
        int ronda = gestorRondas != null ? gestorRondas.RondaActual : 0;
        if (ronda != rondaContada)
        {
            rondaContada = ronda;
            soltadosEstaRonda = 0;
        }

        if (soltadosEstaRonda >= maxPorRonda) return;
        if (Random.value > probabilidadCaida) return;

        soltadosEstaRonda++;
        CrearPowerUp(ElegirTipo(), posicion);
    }

    TipoPowerUp ElegirTipo()
    {
        int total = pesoMunicion + pesoBotiquin + pesoDanoDoble + pesoDisparoRapido + pesoBombardeo + pesoChaleco;
        int r = Random.Range(0, Mathf.Max(total, 1));

        if ((r -= pesoMunicion) < 0) return TipoPowerUp.MunicionMaxima;
        if ((r -= pesoBotiquin) < 0) return TipoPowerUp.Botiquin;
        if ((r -= pesoDanoDoble) < 0) return TipoPowerUp.DanoDoble;
        if ((r -= pesoDisparoRapido) < 0) return TipoPowerUp.DisparoRapido;
        if ((r -= pesoChaleco) < 0) return TipoPowerUp.Chaleco;
        return TipoPowerUp.Bombardeo;
    }

    void CrearPowerUp(TipoPowerUp tipo, Vector3 posicion)
    {
        // Por ahora el power-up es una esfera brillante.
        // Mas adelante la cambiamos por un modelo 3D (caja de municion, botiquin, etc.)
        GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        obj.name = "PowerUp_" + tipo;
        obj.transform.position = posicion + Vector3.up * 1f;
        obj.transform.localScale = Vector3.one * 0.6f;

        SphereCollider col = obj.GetComponent<SphereCollider>();
        col.isTrigger = true;
        col.radius = 1.5f;

        Rigidbody rb = obj.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;

        Color color = ColorDe(tipo);
        Renderer rend = obj.GetComponent<Renderer>();
        rend.material.color = color;
        rend.material.EnableKeyword("_EMISSION");
        rend.material.SetColor("_EmissionColor", color * 2f);

        Light luz = obj.AddComponent<Light>();
        luz.type = LightType.Point;
        luz.color = color;
        luz.range = 4f;
        luz.intensity = 3f;

        PowerUp p = obj.AddComponent<PowerUp>();
        p.tipo = tipo;
        p.gestor = this;
        p.tiempoDeVida = tiempoEnElPiso;
    }

    public static Color ColorDe(TipoPowerUp tipo)
    {
        switch (tipo)
        {
            case TipoPowerUp.MunicionMaxima: return new Color(1f, 0.85f, 0.1f);  // amarillo
            case TipoPowerUp.Botiquin:       return new Color(0.2f, 1f, 0.3f);   // verde
            case TipoPowerUp.DanoDoble:      return new Color(1f, 0.15f, 0.15f); // rojo
            case TipoPowerUp.DisparoRapido:  return new Color(0.2f, 0.6f, 1f);   // azul
            case TipoPowerUp.Chaleco:        return new Color(0.85f, 0.88f, 0.95f); // plateado
            default:                         return new Color(1f, 0.5f, 0.05f);  // naranja (bombardeo)
        }
    }

    // El PowerUp llama esto cuando el jugador lo toca
    public void Activar(TipoPowerUp tipo)
    {
        switch (tipo)
        {
            case TipoPowerUp.MunicionMaxima:
                RecargarMunicion();
                if (Granadas.Instancia != null) Granadas.Instancia.RecargarTodo();
                BrazosAnimados.RellenarTodas();
                MostrarMensaje("¡MUNICIÓN MÁXIMA!");
                break;

            case TipoPowerUp.Botiquin:
                if (vidaJugador != null) vidaJugador.Heal(vidaJugador.MaxHealth);
                MostrarMensaje("¡VIDA RECUPERADA!");
                break;

            case TipoPowerUp.DanoDoble:
                finDanoDoble = Time.time + duracionEfectos;
                MostrarMensaje("¡DAÑO DOBLE!");
                break;

            case TipoPowerUp.DisparoRapido:
                finDisparoRapido = Time.time + duracionEfectos;
                MostrarMensaje("¡DISPARO RÁPIDO!");
                break;

            case TipoPowerUp.Chaleco:
                if (global::Chaleco.Instancia != null) global::Chaleco.Instancia.Llenar();
                MostrarMensaje("¡CHALECO NUEVO!");
                break;

            case TipoPowerUp.Bombardeo:
                Bombardear();
                MostrarMensaje("¡BOMBARDEO!");
                break;
        }
    }

    void RecargarMunicion()
    {
        if (armasJugador == null) return;
        for (int i = 0; i < 9; i++)
        {
            WeaponController arma = armasJugador.GetWeaponAtSlotIndex(i);
            if (arma != null)
            {
                // Usar municion negativa = llenar el cargador
                arma.UseAmmo(-arma.MaxAmmo);
            }
        }
    }

    void Bombardear()
    {
        // Elimina a todos los enemigos vivos del mapa
        EnemyController[] enemigos = FindObjectsByType<EnemyController>(FindObjectsSortMode.None);
        foreach (EnemyController enemigo in enemigos)
        {
            Health vida = enemigo.GetComponent<Health>();
            if (vida != null) vida.Kill();
        }
    }

    void Update()
    {
        // Revisar los efectos 4 veces por segundo
        if (Time.time < proximaRevision) return;
        proximaRevision = Time.time + 0.25f;

        ActualizarDanoDoble(Time.time < finDanoDoble);
        ActualizarDisparoRapido(Time.time < finDisparoRapido);
    }

    void ActualizarDanoDoble(bool activo)
    {
        if (activo)
        {
            // A cada parte de los enemigos que recibe dano le subimos el multiplicador.
            // Se revisa seguido para incluir a los enemigos que van apareciendo.
            Damageable[] partes = FindObjectsByType<Damageable>(FindObjectsSortMode.None);
            foreach (Damageable parte in partes)
            {
                if (multiplicadorOriginal.ContainsKey(parte)) continue;
                if (parte.GetComponentInParent<EnemyController>() == null) continue;

                multiplicadorOriginal[parte] = parte.DamageMultiplier;
                parte.DamageMultiplier *= multiplicadorDano;
            }
        }
        else if (multiplicadorOriginal.Count > 0)
        {
            foreach (KeyValuePair<Damageable, float> par in multiplicadorOriginal)
            {
                if (par.Key != null) par.Key.DamageMultiplier = par.Value;
            }
            multiplicadorOriginal.Clear();
        }
    }

    void ActualizarDisparoRapido(bool activo)
    {
        if (armasJugador == null) return;

        if (activo && !disparoRapidoAplicado)
        {
            for (int i = 0; i < 9; i++)
            {
                WeaponController arma = armasJugador.GetWeaponAtSlotIndex(i);
                if (arma == null || cadenciaOriginal.ContainsKey(arma)) continue;

                cadenciaOriginal[arma] = arma.DelayBetweenShots;
                arma.DelayBetweenShots *= multiplicadorCadencia;
            }
            disparoRapidoAplicado = true;
        }
        else if (!activo && disparoRapidoAplicado)
        {
            foreach (KeyValuePair<WeaponController, float> par in cadenciaOriginal)
            {
                if (par.Key != null) par.Key.DelayBetweenShots = par.Value;
            }
            cadenciaOriginal.Clear();
            disparoRapidoAplicado = false;
        }
    }

    void MostrarMensaje(string texto)
    {
        mensaje = texto;
        finMensaje = Time.time + 2f;
    }
}
