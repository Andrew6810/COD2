using UnityEngine;
using UnityEngine.AI;
using Unity.FPS.AI;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

// Cerebro tactico de los soldados (reemplaza la IA de la plantilla).
//  - Usan COBERTURAS: se esconden detras de muros, jardineras, columnas, toldos...
//  - Se asoman por un lado (o por encima si la cobertura es baja), disparan una
//    rafaga y vuelven a esconderse.
//  - Avanzan de cobertura en cobertura corriendo; solo unos pocos avanzan a la vez
//    mientras los demas cubren disparando.
//  - Roles: asaltante (flanquea y se acerca mucho), fusilero (media distancia),
//    tirador (lejos y prefiere sitios altos).
//  - Tardan un poquito en reaccionar, fallan mas los primeros tiros, se esconden
//    si les apuntan o los hieren, y si los flanquean buscan otra cobertura.
// Lo pone solo el GestorRondas al crear cada enemigo.
[RequireComponent(typeof(EnemyController))]
public class IASoldado : MonoBehaviour
{
    public enum Rol { Asaltante, Fusilero, Tirador }
    public enum Estado { Acercarse, Combatir, Cubrirse, Buscar, EnCobertura, Asomarse }

    [Header("Velocidades")]
    public float velocidadCaminar = 2.2f;
    public float velocidadCorrer = 5f;

    [Header("Combate")]
    public float rangoDisparo = 28f;

    // ---- Lo llena TipoSoldado antes de que arranque (si no, se escoge al azar) ----
    [HideInInspector] public bool rolFijo;
    [HideInInspector] public Rol rolFijoValor;
    [HideInInspector] public float distanciaMin = -1f, distanciaMax = -1f;
    [HideInInspector] public float multRafaga = 1f, multPausa = 1f;

    public Rol RolActual { get; private set; }
    public Estado EstadoActual { get; private set; }
    public bool Disparando { get; private set; }

    // Para las animaciones y el laser: el soldado tiene el arma arriba apuntando
    public bool Apuntando => Disparando || EstadoActual == Estado.Combatir || EstadoActual == Estado.Asomarse
                             || (EstadoActual == Estado.EnCobertura && loVeo);

    // Segundos que faltan para la proxima rafaga (lo usa el laser del francotirador)
    public float TiempoParaDisparar => Disparando ? 0f : Mathf.Max(0f, finPausa - Time.time);

    // ---- Datos compartidos entre todos los soldados ----
    static int contadorSoldados;
    static int avanzando;
    static GestorRondas rondas;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reiniciar()
    {
        contadorSoldados = 0;
        avanzando = 0;
        rondas = null;
    }

    EnemyController controlador;
    NavMeshAgent agente;
    Health vida;
    Transform jugador;
    Transform puntoJugador;
    Camera camaraJugador;

    // Percepcion
    bool loVeo;
    bool meApuntan;
    float ultimaVezVisto = -100f;
    float vistoDesde = -1f;
    float reaccionHasta;
    float proximaPercepcion;
    Vector3 ultimaPosicionVista;

    // Cobertura
    SistemaCoberturas.Punto cobertura;
    Vector3 puntoAsomarse;
    bool asomaEnSitio;
    bool llegoAsomada;
    int asomadas;
    float proximaRevisionCobertura;
    float proximaBusquedaCobertura;

    // Movimiento
    float anguloPreferido;
    float distanciaPreferida;
    Vector3 ladoFlanqueo;
    Vector3 destino;
    bool tieneDestino;
    bool correr;
    float proximoReplan;
    float finEstado;
    float tiempoQuieto;
    bool cuentaComoAvanzando;

    // Disparo
    float finRafaga;
    float finPausa;

    // Tote: distraido mirando el petardo / aturdido por el estallido
    float distraidoHasta, aturdidoHasta;

    public void Distraer(Vector3 punto, float segundos)
    {
        if (!enabled || agente == null) return;   // macheteros del apagon no se distraen
        distraidoHasta = Time.time + segundos;
        ultimaPosicionVista = punto;
        loVeo = false;
        Disparando = false;
        CambiarEstado(Estado.Buscar);
        IrA(punto);
    }

    // Ronda apagon: deja de disparar y le pasa el control a IAMachetero
    public void ModoMachetero()
    {
        Disparando = false;
        EstadoActual = Estado.Acercarse;
        enabled = false;
    }

    public void Aturdir(float segundos)
    {
        aturdidoHasta = Time.time + segundos;
        Disparando = false;
    }

    // En Awake (y no en Start) para que funcione aunque este script se apague
    // antes de arrancar (los macheteros del apagon lo apagan de una)
    void Awake()
    {
        controlador = GetComponent<EnemyController>();
        agente = GetComponent<NavMeshAgent>();
        // La plantilla lanza estos avisos sin revisar si alguien los escucha.
        if (controlador != null)
        {
            controlador.onDetectedTarget += AvisoVacio;
            controlador.onLostTarget += AvisoVacio;
            controlador.onAttack += AvisoVacio;
        }
    }

    void Start()
    {
        vida = GetComponent<Health>();
        if (vida != null) vida.OnDamaged += AlRecibirDano;

        PlayerCharacterController pj = FindAnyObjectByType<PlayerCharacterController>();
        if (pj != null)
        {
            jugador = pj.transform;
            Actor actor = pj.GetComponent<Actor>();
            puntoJugador = actor != null && actor.AimPoint != null ? actor.AimPoint : jugador;
            camaraJugador = pj.PlayerCamera;
        }
        if (rondas == null) rondas = FindAnyObjectByType<GestorRondas>();

        float r = Random.value;
        RolActual = r < 0.35f ? Rol.Asaltante : (r < 0.8f ? Rol.Fusilero : Rol.Tirador);
        if (rolFijo) RolActual = rolFijoValor;

        switch (RolActual)
        {
            case Rol.Asaltante: distanciaPreferida = Random.Range(5f, 9f); break;
            case Rol.Fusilero: distanciaPreferida = Random.Range(10f, 16f); break;
            default: distanciaPreferida = Random.Range(18f, 26f); break;
        }
        if (distanciaMin >= 0f && distanciaMax >= distanciaMin) distanciaPreferida = Random.Range(distanciaMin, distanciaMax);

        contadorSoldados++;
        anguloPreferido = (contadorSoldados * 137.5f) % 360f;
        ladoFlanqueo = Quaternion.Euler(0f, anguloPreferido, 0f) * Vector3.forward;

        if (agente != null)
        {
            agente.acceleration = 16f;
            agente.angularSpeed = 600f;
            agente.stoppingDistance = 0.25f;
            agente.autoBraking = true;
        }

        SistemaCoberturas.Preparar();
        CambiarEstado(Estado.Acercarse);
    }

    void OnDestroy()
    {
        if (vida != null) vida.OnDamaged -= AlRecibirDano;
        if (controlador != null)
        {
            controlador.onDetectedTarget -= AvisoVacio;
            controlador.onLostTarget -= AvisoVacio;
            controlador.onAttack -= AvisoVacio;
        }
        MarcarAvanzando(false);
        SistemaCoberturas.Liberar(cobertura, this);
    }

    void AvisoVacio() { }

    float Agresividad => rondas != null ? Mathf.Clamp01((rondas.RondaActual - 1) / 12f) : 0f;
    bool JugadorVivo => jugador != null && jugador.gameObject.activeInHierarchy;
    Vector3 OjosJugador => camaraJugador != null ? camaraJugador.transform.position : puntoJugador.position + Vector3.up * 0.4f;

    void Update()
    {
        if (controlador == null || agente == null || !agente.isOnNavMesh || !JugadorVivo || puntoJugador == null) return;

        if (Time.time < aturdidoHasta)
        {
            // Aturdido: se queda quieto sin disparar
            Disparando = false;
            agente.isStopped = true;
            return;
        }
        agente.isStopped = false;

        Percibir();
        float distancia = Distancia2D(transform.position, jugador.position);

        switch (EstadoActual)
        {
            case Estado.Acercarse: Acercarse(distancia); break;
            case Estado.EnCobertura: EnCobertura(distancia); break;
            case Estado.Asomarse: Asomarse(); break;
            case Estado.Combatir: Combatir(distancia); break;
            case Estado.Cubrirse: Cubrirse(); break;
            case Estado.Buscar: Buscar(); break;
        }

        RevisarAtasco();
    }

    // ---------------------------------------------------------------
    // Percepcion
    // ---------------------------------------------------------------

    void Percibir()
    {
        if (Time.time < proximaPercepcion) return;
        proximaPercepcion = Time.time + 0.1f;

        bool antes = loVeo;
        loVeo = Time.time >= distraidoHasta && VeoAlJugador();   // distraido con el tote no ve al jugador
        if (loVeo)
        {
            ultimaPosicionVista = jugador.position;
            ultimaVezVisto = Time.time;
            if (!antes)
            {
                // Un instante para reaccionar (menos en rondas altas)
                vistoDesde = Time.time;
                reaccionHasta = Time.time + Random.Range(0.25f, 0.6f) * (1f - Agresividad * 0.5f);
            }
        }
        else vistoDesde = -1f;

        meApuntan = false;
        if (loVeo && camaraJugador != null)
        {
            Vector3 d = (transform.position + Vector3.up * 1.2f) - camaraJugador.transform.position;
            meApuntan = d.magnitude < 45f && Vector3.Dot(camaraJugador.transform.forward, d.normalized) > 0.985f;
        }
    }

    bool VeoAlJugador()
    {
        Vector3 origen = controlador.DetectionModule != null && controlador.DetectionModule.DetectionSourcePoint != null
            ? controlador.DetectionModule.DetectionSourcePoint.position
            : transform.position + Vector3.up * 1.6f;
        return HayVista(origen, (rangoDisparo + 15f) * RondasEspeciales.MultiplicadorVision);   // apagon/aguacero: ven menos
    }

    // ¿Desde este punto se ve el pecho del jugador?
    bool HayVista(Vector3 origen, float alcance)
    {
        Vector3 dir = puntoJugador.position - origen;
        float dist = dir.magnitude;
        if (dist > alcance || dist < 0.01f) return false;
        RaycastHit[] golpes = Physics.RaycastAll(origen, dir / dist, dist, ~0, QueryTriggerInteraction.Ignore);
        float masCerca = float.MaxValue;
        Transform primero = null;
        foreach (RaycastHit g in golpes)
        {
            if (g.collider.transform.IsChildOf(transform)) continue;
            if (g.collider.name == "ParedInvisible") continue;
            if (g.distance < masCerca) { masCerca = g.distance; primero = g.collider.transform; }
        }
        return primero == null || primero.IsChildOf(jugador);
    }

    // ---------------------------------------------------------------
    // Estados
    // ---------------------------------------------------------------

    void Acercarse(float distancia)
    {
        if (Time.time >= proximoReplan || !tieneDestino)
        {
            proximoReplan = Time.time + Random.Range(3f, 5f);

            SistemaCoberturas.Punto nueva = PuedeAvanzar() ? BuscarCobertura(24f, false) : null;
            if (nueva != null)
            {
                TomarCobertura(nueva);
                IrA(nueva.pos);
                correr = Vector3.Distance(transform.position, nueva.pos) > 4f || loVeo;
                MarcarAvanzando(true);
            }
            else if (cobertura != null)
            {
                // No puede avanzar ahora: quedarse en la que tiene
                IrA(cobertura.pos);
                MarcarAvanzando(false);
            }
            else
            {
                // No hay cobertura cerca: pelear al descubierto o acercarse por un lado
                if (loVeo && distancia <= Mathf.Min(rangoDisparo, distanciaPreferida + 4f))
                {
                    CambiarEstado(Estado.Combatir);
                    return;
                }
                IrA(PuntoAlrededorDelJugador(anguloPreferido + Random.Range(-30f, 30f), distanciaPreferida));
                correr = distancia > distanciaPreferida + 8f || Random.value < 0.35f + Agresividad * 0.3f;
            }
        }

        if (cobertura != null && LlegoAlDestino())
        {
            CambiarEstado(Estado.EnCobertura);
            return;
        }
        if (RutaMala())
        {
            SoltarCobertura();
            anguloPreferido += Random.Range(40f, 90f);
            proximoReplan = 0f;
        }

        // Si le estan apuntando al descubierto: correr a cubrirse ya
        if (meApuntan && cobertura == null && Time.time >= proximaBusquedaCobertura)
        {
            proximaBusquedaCobertura = Time.time + 1f;
            proximoReplan = 0f;
        }

        // Disparar caminando (no corriendo); el tirador no dispara en movimiento
        bool puedeDisparar = loVeo && !correr && RolActual != Rol.Tirador && distancia <= rangoDisparo;
        if (puedeDisparar) DispararRafagas(); else Disparando = false;

        agente.speed = correr ? velocidadCorrer : velocidadCaminar;
        agente.updateRotation = !Disparando;
        if (Disparando) controlador.OrientTowards(jugador.position);
    }

    void EnCobertura(float distancia)
    {
        MarcarAvanzando(false);
        Disparando = false;
        agente.speed = velocidadCorrer;
        bool llego = LlegoAlDestino();
        agente.updateRotation = !llego;
        if (llego) controlador.OrientTowards(loVeo ? jugador.position : ultimaPosicionVista);

        if (cobertura == null) { CambiarEstado(Estado.Acercarse); return; }

        // ¿Lo flanquearon? Si la cobertura ya no lo tapa, buscar otra
        if (Time.time >= proximaRevisionCobertura)
        {
            proximaRevisionCobertura = Time.time + 0.4f;
            if (llego && !SistemaCoberturas.Protege(cobertura, OjosJugador))
            {
                SoltarCobertura();
                correr = true;
                CambiarEstado(Estado.Acercarse);
                return;
            }
        }

        // Muy lejos del jugador: avanzar
        if (distancia > distanciaPreferida + 10f && PuedeAvanzar())
        {
            CambiarEstado(Estado.Acercarse);
            return;
        }

        if (Time.time < finEstado || !llego) return;

        // Se acabo la espera: avanzar a una cobertura mas cerca, o asomarse a disparar
        bool quiereAvanzar = (RolActual == Rol.Asaltante && asomadas >= 1)
                          || (RolActual == Rol.Fusilero && asomadas >= 2 && Random.value < 0.6f)
                          || distancia > distanciaPreferida + 5f;
        if (quiereAvanzar && PuedeAvanzar())
        {
            asomadas = 0;
            if (RolActual == Rol.Asaltante) distanciaPreferida = Mathf.Max(3f, distanciaPreferida - 2f);
            CambiarEstado(Estado.Acercarse);
            return;
        }

        if (CalcularAsomada()) CambiarEstado(Estado.Asomarse);
        else
        {
            // Desde aqui no hay como verlo: cambiar de sitio
            SoltarCobertura();
            CambiarEstado(Estado.Acercarse);
        }
    }

    void Asomarse()
    {
        agente.updateRotation = false;
        agente.speed = velocidadCaminar * 1.15f;
        controlador.OrientTowards(jugador.position);

        if (!llegoAsomada)
        {
            Disparando = false;
            if (LlegoAlDestino() || loVeo)
            {
                llegoAsomada = true;
                // Apuntar antes del primer tiro (el francotirador apunta mas, con su laser)
                finPausa = Time.time + (RolActual == Rol.Tirador ? 1.3f : Random.Range(0.15f, 0.4f));
                finRafaga = 0f;
                finEstado = finPausa + Random.Range(1f, 2.2f) * multRafaga * (1f + Agresividad * 0.4f);
            }
            else if (Time.time > finEstado) VolverACobertura();
            return;
        }

        if (loVeo) DispararRafagas(); else Disparando = false;

        bool loPerdio = !loVeo && Time.time - ultimaVezVisto > 0.8f;
        if (Time.time >= finEstado || loPerdio) VolverACobertura();
    }

    void VolverACobertura()
    {
        asomadas++;
        Disparando = false;
        if (cobertura != null)
        {
            IrA(cobertura.pos);
            CambiarEstado(Estado.EnCobertura);
        }
        else CambiarEstado(Estado.Acercarse);
    }

    // Pelea al descubierto (cuando no hay coberturas cerca)
    void Combatir(float distancia)
    {
        if (!loVeo)
        {
            Disparando = false;
            if (Time.time - ultimaVezVisto > 1.2f) CambiarEstado(Estado.Buscar);
            return;
        }
        if (distancia > Mathf.Max(distanciaPreferida + 8f, rangoDisparo))
        {
            CambiarEstado(Estado.Acercarse);
            return;
        }

        // Cada rato mirar si aparecio una cobertura cerca
        if (Time.time >= proximaBusquedaCobertura)
        {
            proximaBusquedaCobertura = Time.time + (meApuntan ? 0.6f : 1.8f);
            SistemaCoberturas.Punto c = BuscarCobertura(14f, false);
            if (c != null)
            {
                TomarCobertura(c);
                CambiarEstado(Estado.Acercarse);
                IrA(c.pos);
                correr = true;
                proximoReplan = Time.time + 4f;
                return;
            }
        }

        agente.updateRotation = false;
        agente.speed = velocidadCaminar * 0.85f;
        controlador.OrientTowards(jugador.position);

        // Moverse de lado solo a sitios desde donde lo siga viendo
        if (Time.time >= proximoReplan || LlegoAlDestino())
        {
            proximoReplan = Time.time + Random.Range(1.5f, 3f);
            Vector3 haciaJugador = jugador.position - transform.position; haciaJugador.y = 0f;
            Vector3 lado = Vector3.Cross(Vector3.up, haciaJugador.normalized) * (Random.value < 0.5f ? -1f : 1f);
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = transform.position + lado * Random.Range(1.5f, 4f) * (i == 1 ? -1f : 1f);
                if (RolActual == Rol.Asaltante && distancia > 4f) p += haciaJugador.normalized * Random.Range(1f, 2.5f);
                if (!NavMesh.SamplePosition(p, out NavMeshHit h, 1.5f, NavMesh.AllAreas)) continue;
                if (!HayVista(h.position + Vector3.up * 1.5f, rangoDisparo + 15f)) continue;
                IrA(h.position);
                break;
            }
        }

        DispararRafagas();
    }

    void Cubrirse()
    {
        Disparando = false;
        agente.updateRotation = true;
        agente.speed = velocidadCorrer;
        if (cobertura != null && LlegoAlDestino())
        {
            CambiarEstado(Estado.EnCobertura);
            finEstado = Time.time + Random.Range(3f, 5f); // esperar mas cuando esta herido
            return;
        }
        if (Time.time >= finEstado || RutaMala()) CambiarEstado(Estado.Acercarse);
    }

    void Buscar()
    {
        Disparando = false;
        agente.updateRotation = true;
        agente.speed = velocidadCaminar * 1.2f;
        if (loVeo)
        {
            CambiarEstado(Estado.Acercarse);
            return;
        }
        if (!tieneDestino) IrA(ultimaPosicionVista);
        if (LlegoAlDestino() || Time.time >= finEstado) CambiarEstado(Estado.Acercarse);
    }

    void CambiarEstado(Estado nuevo)
    {
        Estado anterior = EstadoActual;
        EstadoActual = nuevo;
        switch (nuevo)
        {
            case Estado.Acercarse:
                tieneDestino = false;
                proximoReplan = 0f;
                break;
            case Estado.EnCobertura:
                finEstado = Time.time + (RolActual == Rol.Tirador ? Random.Range(0.8f, 1.8f) : Random.Range(1f, 2.6f)) * (1f - Agresividad * 0.4f);
                proximaRevisionCobertura = Time.time + 0.6f;
                if (cobertura != null && anterior != Estado.Asomarse) IrA(cobertura.pos);
                break;
            case Estado.Asomarse:
                llegoAsomada = false;
                finEstado = Time.time + 4f;
                if (!asomaEnSitio) IrA(puntoAsomarse);
                break;
            case Estado.Combatir:
                tieneDestino = false;
                proximoReplan = 0f;
                proximaBusquedaCobertura = Time.time + 1.5f;
                finPausa = Mathf.Max(finPausa, Time.time + Random.Range(0.2f, 0.5f));
                finRafaga = 0f;
                break;
            case Estado.Cubrirse:
                finEstado = Time.time + 6f;
                break;
            case Estado.Buscar:
                tieneDestino = false;
                finEstado = Time.time + 7f;
                break;
        }
    }

    // ---------------------------------------------------------------
    // Disparo
    // ---------------------------------------------------------------

    void DispararRafagas()
    {
        if (Time.time < reaccionHasta) { Disparando = false; return; }

        if (Time.time >= finPausa)
        {
            if (finRafaga <= finPausa)
                finRafaga = Time.time + Random.Range(0.8f, 2f) * (1f + Agresividad * 0.5f) * multRafaga;

            if (Time.time < finRafaga)
            {
                Disparando = true;
                controlador.TryAtack(ObjetivoConError());
            }
            else
            {
                Disparando = false;
                finPausa = Time.time + Random.Range(0.6f, 1.6f) * (1f - Agresividad * 0.5f) * multPausa;
            }
        }
        else Disparando = false;
    }

    // Los primeros tiros fallan mas; mientras mas tiempo lo ve, mejor apunta
    Vector3 ObjetivoConError()
    {
        float viendo = vistoDesde > 0f ? Time.time - vistoDesde : 0f;
        float error = Mathf.Lerp(1.1f, 0.12f, Mathf.Clamp01(viendo / 2.5f)) * (1f - Agresividad * 0.3f);
        CharacterController cc = jugador.GetComponent<CharacterController>();
        if (cc != null && cc.velocity.magnitude > 4f) error += 0.3f; // corriendo es mas dificil de pegarle
        return puntoJugador.position + Random.insideUnitSphere * error;
    }

    // ---------------------------------------------------------------
    // Reacciones
    // ---------------------------------------------------------------

    void AlRecibirDano(float dano, GameObject fuente)
    {
        if (vida == null || vida.CurrentHealth <= 0f || jugador == null) return;
        ultimaPosicionVista = jugador.position;
        float proporcion = vida.CurrentHealth / Mathf.Max(1f, vida.MaxHealth);

        // Herido de gravedad: retirarse a una cobertura mas lejana
        if (EstadoActual != Estado.Cubrirse && proporcion < 0.45f && Random.value < 0.65f - Agresividad * 0.3f)
        {
            SistemaCoberturas.Punto c = BuscarCobertura(26f, true);
            if (c != null)
            {
                TomarCobertura(c);
                CambiarEstado(Estado.Cubrirse);
                IrA(c.pos);
                return;
            }
        }

        switch (EstadoActual)
        {
            case Estado.Asomarse:
                if (Random.value < 0.6f) VolverACobertura();
                break;
            case Estado.EnCobertura:
                // Le estan pegando a traves de la cobertura: cambiar de sitio
                if (cobertura != null && !SistemaCoberturas.Protege(cobertura, OjosJugador))
                {
                    SoltarCobertura();
                    correr = true;
                    CambiarEstado(Estado.Acercarse);
                }
                break;
            case Estado.Acercarse:
            case Estado.Combatir:
            case Estado.Buscar:
                if (cobertura == null)
                {
                    proximoReplan = 0f;
                    proximaBusquedaCobertura = 0f;
                    correr = true;
                    if (EstadoActual == Estado.Buscar) CambiarEstado(Estado.Acercarse);
                }
                break;
        }
    }

    // ---------------------------------------------------------------
    // Coberturas
    // ---------------------------------------------------------------

    SistemaCoberturas.Punto BuscarCobertura(float radio, bool masLejos)
    {
        float min = RolActual == Rol.Asaltante ? 2f : distanciaPreferida - 4f;
        float max = distanciaPreferida + 4f;
        if (masLejos)
        {
            float actual = Distancia2D(transform.position, jugador.position);
            min = Mathf.Max(min, actual + 3f);
            max = min + 10f;
        }
        Vector3 lado = RolActual == Rol.Asaltante ? ladoFlanqueo : Vector3.zero;
        return SistemaCoberturas.Buscar(this, transform.position, jugador.position, OjosJugador,
                                        Mathf.Max(1.5f, min), max, radio, lado, RolActual == Rol.Tirador);
    }

    void TomarCobertura(SistemaCoberturas.Punto p)
    {
        if (p == cobertura) return;
        SistemaCoberturas.Liberar(cobertura, this);
        cobertura = p;
        SistemaCoberturas.Ocupar(p, this);
    }

    void SoltarCobertura()
    {
        SistemaCoberturas.Liberar(cobertura, this);
        cobertura = null;
    }

    // Donde asomarse: por encima (cobertura baja) o por un lado
    bool CalcularAsomada()
    {
        if (cobertura == null) return false;
        if (HayVista(cobertura.pos + Vector3.up * 1.5f, rangoDisparo + 15f))
        {
            puntoAsomarse = cobertura.pos;
            asomaEnSitio = true;
            return true;
        }
        Vector3 perp = Vector3.Cross(Vector3.up, cobertura.haciaMuro).normalized;
        float primerLado = Random.value < 0.5f ? 1f : -1f;
        foreach (float dist in new[] { 0.9f, 1.5f, 2.2f })
        {
            for (int k = 0; k < 2; k++)
            {
                float s = k == 0 ? primerLado : -primerLado;
                Vector3 cand = cobertura.pos + perp * s * dist - cobertura.haciaMuro * 0.3f;
                if (!NavMesh.SamplePosition(cand, out NavMeshHit h, 0.7f, NavMesh.AllAreas)) continue;
                if (!HayVista(h.position + Vector3.up * 1.5f, rangoDisparo + 15f)) continue;
                puntoAsomarse = h.position;
                asomaEnSitio = false;
                return true;
            }
        }
        return false;
    }

    // Solo unos pocos avanzan al tiempo; los demas cubren
    bool PuedeAvanzar()
    {
        if (cuentaComoAvanzando) return true;
        int maximo = 2 + (rondas != null ? rondas.RondaActual / 4 : 0);
        return avanzando < maximo;
    }

    void MarcarAvanzando(bool si)
    {
        if (si == cuentaComoAvanzando) return;
        cuentaComoAvanzando = si;
        avanzando = Mathf.Max(0, avanzando + (si ? 1 : -1));
    }

    // ---------------------------------------------------------------
    // Utilidades
    // ---------------------------------------------------------------

    static float Distancia2D(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    Vector3 PuntoAlrededorDelJugador(float angulo, float radio)
    {
        return jugador.position + Quaternion.Euler(0f, angulo, 0f) * Vector3.forward * radio;
    }

    void IrA(Vector3 punto)
    {
        if (NavMesh.SamplePosition(punto, out NavMeshHit hit, 4f, NavMesh.AllAreas))
        {
            destino = hit.position;
            tieneDestino = agente.SetDestination(destino);
        }
        else
        {
            destino = jugador.position;
            tieneDestino = agente.SetDestination(destino);
        }
    }

    bool LlegoAlDestino()
    {
        if (!tieneDestino) return true;
        if (agente.pathPending) return false;
        return agente.remainingDistance <= agente.stoppingDistance + 0.35f;
    }

    bool RutaMala()
    {
        return tieneDestino && !agente.pathPending && agente.pathStatus != NavMeshPathStatus.PathComplete;
    }

    void RevisarAtasco()
    {
        bool deberiaMoverse = tieneDestino && !LlegoAlDestino();
        if (deberiaMoverse && agente.velocity.sqrMagnitude < 0.05f)
        {
            tiempoQuieto += Time.deltaTime;
            if (tiempoQuieto > 2f)
            {
                tiempoQuieto = 0f;
                anguloPreferido += Random.Range(-90f, 90f);
                SoltarCobertura();
                CambiarEstado(Estado.Acercarse);
            }
        }
        else tiempoQuieto = 0f;
    }
}
