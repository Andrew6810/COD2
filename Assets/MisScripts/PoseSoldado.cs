using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Animacion "de verdad" para los soldados. Reemplaza el Animator Controller por
// una mezcla hecha por codigo:
//  - Piernas: quieto / caminar / correr mezclados segun la velocidad real, a la
//    velocidad justa para que los pies no patinen. Caminan hacia atras cuando retroceden.
//  - Torso y brazos: la animacion de disparar va SOLO arriba, asi pueden
//    caminar y disparar al tiempo.
//  - Las piernas miran hacia donde camina y el torso gira hacia el jugador
//    (como un soldado real moviendose de lado).
//  - Giros suaves, pasitos al girar en el sitio, retroceso al recibir un tiro,
//    cada soldado con su propio ritmo, cae hacia atras al morir y se hunde al final.
// Lo agrega solo el AnimadorSoldado al cuerpo del soldado.
[DefaultExecutionOrder(-20)]
public class PoseSoldado : MonoBehaviour
{
    // ---- Lo llena el AnimadorSoldado cada frame ----
    [HideInInspector] public Transform raiz;          // el objeto del enemigo (el que se mueve)
    [HideInInspector] public Vector3 velocidad;       // velocidad del NavMeshAgent
    [HideInInspector] public Vector3 objetivo;        // punto al que apunta (pecho del jugador)
    [HideInInspector] public bool apuntando;
    [HideInInspector] public bool disparando;

    // Velocidades a las que se graban las animaciones de Mixamo (m/s, aprox.)
    const float VEL_CAMINAR = 1.8f;
    const float VEL_CORRER = 4.5f;
    const float GIRO_MAX_TORSO = 70f;

    public bool Listo { get; private set; }

    Animator animador;
    PlayableGraph grafo;
    AnimationMixerPlayable piernas;
    AnimationLayerMixerPlayable capas;
    AnimationMixerPlayable principal;
    AnimationClipPlayable pQuieto, pCaminar, pCorrer, pDisparar, pMorir;
    AnimationClip clipMorir;

    Transform spine, chest, upperChest, cabeza;
    RifleEnMano rifle;
    Quaternion desfase;     // rotacion del cuerpo respecto a la raiz al empezar

    float yaw, velYaw;
    float pesoArriba, pesoApuntar, pesoAlinear;
    float giroTorso, inclinacionTorso;
    float ritmo;            // cada soldado camina un poquito distinto

    // Retroceso al recibir tiros
    float golpePitch, golpeYaw, golpeRoll;

    bool muerto;
    float tiempoMuerte, inicioHundir = -1f;

    void Start()
    {
        animador = GetComponent<Animator>();
        if (animador == null || animador.avatar == null || !animador.avatar.isHuman ||
            animador.runtimeAnimatorController == null) return;

        // Buscar las 5 animaciones dentro del controller que ya tiene el soldado.
        // Todas se llaman "mixamo.com", asi que se reconocen por duracion:
        // correr (43 cuadros) < disparar (59) < caminar (78) < quieto (514); morir no se repite.
        AnimationClip[] clips = animador.runtimeAnimatorController.animationClips;
        System.Collections.Generic.List<AnimationClip> repetidas = new System.Collections.Generic.List<AnimationClip>();
        foreach (AnimationClip c in clips)
        {
            if (c == null) continue;
            if (!c.isLooping) { if (clipMorir == null) clipMorir = c; }
            else if (!repetidas.Contains(c)) repetidas.Add(c);
        }
        if (clipMorir == null || repetidas.Count < 4)
        {
            Debug.LogWarning("[PoseSoldado] No encontre las 5 animaciones (" + repetidas.Count + " repetidas, morir=" + (clipMorir != null) + "). Uso la animacion vieja.");
            return;
        }
        repetidas.Sort((a, b) => a.length.CompareTo(b.length));
        AnimationClip clipCorrer = repetidas[0];
        AnimationClip clipDisparar = repetidas[1];
        AnimationClip clipCaminar = repetidas[2];
        AnimationClip clipQuieto = repetidas[repetidas.Count - 1];

        animador.applyRootMotion = false;

        grafo = PlayableGraph.Create("Soldado_" + name);
        grafo.SetTimeUpdateMode(DirectorUpdateMode.GameTime);

        pQuieto = Clip(clipQuieto, true);
        pCaminar = Clip(clipCaminar, true);
        pCorrer = Clip(clipCorrer, true);
        pDisparar = Clip(clipDisparar, true);
        pMorir = Clip(clipMorir, false);

        piernas = AnimationMixerPlayable.Create(grafo, 3);
        grafo.Connect(pQuieto, 0, piernas, 0);
        grafo.Connect(pCaminar, 0, piernas, 1);
        grafo.Connect(pCorrer, 0, piernas, 2);
        piernas.SetInputWeight(0, 1f);

        // Mascara: solo torso, cabeza y brazos
        AvatarMask mascara = new AvatarMask();
        for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            mascara.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
        mascara.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
        mascara.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
        mascara.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
        mascara.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
        mascara.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
        mascara.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
        mascara.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftHandIK, true);
        mascara.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightHandIK, true);

        capas = AnimationLayerMixerPlayable.Create(grafo, 2);
        grafo.Connect(piernas, 0, capas, 0);
        grafo.Connect(pDisparar, 0, capas, 1);
        capas.SetInputWeight(0, 1f);
        capas.SetInputWeight(1, 0f);
        capas.SetLayerMaskFromAvatarMask(1u, mascara);

        principal = AnimationMixerPlayable.Create(grafo, 2);
        grafo.Connect(capas, 0, principal, 0);
        grafo.Connect(pMorir, 0, principal, 1);
        principal.SetInputWeight(0, 1f);
        principal.SetInputWeight(1, 0f);
        pMorir.Pause();

        AnimationPlayableOutput salida = AnimationPlayableOutput.Create(grafo, "Salida", animador);
        salida.SetSourcePlayable(principal);
        grafo.Play();

        // Que no caminen todos al mismo compas
        ritmo = Random.Range(0.92f, 1.08f);
        pQuieto.SetTime(Random.Range(0f, clipQuieto.length));
        pCaminar.SetTime(Random.Range(0f, clipCaminar.length));
        pCorrer.SetTime(Random.Range(0f, clipCorrer.length));
        pDisparar.SetTime(Random.Range(0f, clipDisparar.length));

        spine = animador.GetBoneTransform(HumanBodyBones.Spine);
        chest = animador.GetBoneTransform(HumanBodyBones.Chest);
        upperChest = animador.GetBoneTransform(HumanBodyBones.UpperChest);
        cabeza = animador.GetBoneTransform(HumanBodyBones.Head);
        if (raiz != null) rifle = raiz.GetComponent<RifleEnMano>();

        Transform padre = raiz != null ? raiz : transform.parent;
        desfase = padre != null ? Quaternion.Inverse(Quaternion.Euler(0f, padre.eulerAngles.y, 0f)) * transform.rotation : transform.rotation;
        yaw = padre != null ? padre.eulerAngles.y : transform.eulerAngles.y;

        Listo = true;
    }

    // Ronda apagon: cambiar el correr/caminar/quieto con fusil por animaciones sin arma
    // (las del jefe sirven porque todos los modelos son humanoides)
    public bool ModoMachete(AnimationClip correr, AnimationClip quieto)
    {
        if (!Listo || !grafo.IsValid()) return false;
        if (correr != null)
        {
            pCorrer = Cambiar(2, pCorrer, correr);
            pCaminar = Cambiar(1, pCaminar, correr);
        }
        if (quieto != null) pQuieto = Cambiar(0, pQuieto, quieto);
        return true;
    }

    AnimationClipPlayable Cambiar(int entrada, AnimationClipPlayable viejo, AnimationClip clip)
    {
        float peso = piernas.GetInputWeight(entrada);
        grafo.Disconnect(piernas, entrada);
        if (viejo.IsValid()) viejo.Destroy();
        AnimationClipPlayable nuevo = Clip(clip, true);
        nuevo.SetTime(Random.Range(0f, clip.length));
        grafo.Connect(nuevo, 0, piernas, entrada);
        piernas.SetInputWeight(entrada, peso);
        return nuevo;
    }

    AnimationClipPlayable Clip(AnimationClip c, bool pies)
    {
        AnimationClipPlayable p = AnimationClipPlayable.Create(grafo, c);
        p.SetApplyFootIK(pies);
        return p;
    }

    void OnDestroy()
    {
        if (grafo.IsValid()) grafo.Destroy();
    }

    // ---------------------------------------------------------------
    // Llamados desde el AnimadorSoldado
    // ---------------------------------------------------------------

    public void Golpe()
    {
        if (!Listo || muerto) return;
        golpePitch += Random.Range(9f, 16f);
        golpeYaw += Random.Range(-12f, 12f);
        golpeRoll += Random.Range(-6f, 6f);
        golpePitch = Mathf.Min(golpePitch, 28f);
    }

    public void Morir(Vector3 desde, float tiempoCuerpo)
    {
        if (!Listo || muerto) return;
        muerto = true;
        tiempoMuerte = Time.time;

        // Mirar hacia quien lo mato, para caer hacia atras (lejos del jugador)
        Vector3 dir = desde - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.01f) yaw = Quaternion.LookRotation(dir).eulerAngles.y + Random.Range(-25f, 25f);

        // Al morir se apaga la mezcla por codigo y el Animator normal
        // pone su estado "Morir" (asi funcionaba bien antes)
        if (grafo.IsValid()) grafo.Destroy();
        animador.enabled = true;
        animador.applyRootMotion = false;
        animador.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animador.speed = Random.Range(0.9f, 1.12f);
        animador.Play("Morir", 0, 0f);
        animador.Update(0f);

        golpePitch += 15f;
        inicioHundir = Time.time + Mathf.Max(0.5f, tiempoCuerpo - 1.6f);
    }

    // ---------------------------------------------------------------

    void Update()
    {
        if (!Listo) return;
        float dt = Time.deltaTime;

        // Que el retroceso de los tiros se recupere solo
        float rec = 1f - Mathf.Exp(-9f * dt);
        golpePitch = Mathf.Lerp(golpePitch, 0f, rec);
        golpeYaw = Mathf.Lerp(golpeYaw, 0f, rec);
        golpeRoll = Mathf.Lerp(golpeRoll, 0f, rec);

        if (muerto)
        {
            pesoApuntar = Mathf.MoveTowards(pesoApuntar, 0f, dt * 6f);
            pesoAlinear = 0f;
            return;
        }

        // ----- Hacia donde miran las piernas -----
        Vector3 vel = velocidad; vel.y = 0f;
        float rapidez = vel.magnitude;

        Vector3 haciaObjetivo = objetivo - transform.position; haciaObjetivo.y = 0f;
        bool tieneObjetivo = apuntando && haciaObjetivo.sqrMagnitude > 0.04f;
        Vector3 dirApuntar = tieneObjetivo ? haciaObjetivo.normalized
                                           : (raiz != null ? raiz.forward : transform.forward);

        bool reversa = false;
        Vector3 dirPiernas;
        if (rapidez > 0.35f)
        {
            Vector3 dirMov = vel / rapidez;
            if (tieneObjetivo)
            {
                float a = Vector3.SignedAngle(dirMov, dirApuntar, Vector3.up);
                if (Mathf.Abs(a) <= 125f)
                {
                    // Camina hacia adelante o de lado: piernas hacia el movimiento,
                    // girandolas un poco si el torso no alcanza a voltear tanto
                    float extra = Mathf.Max(0f, Mathf.Abs(a) - GIRO_MAX_TORSO) * Mathf.Sign(a);
                    dirPiernas = Quaternion.Euler(0f, extra, 0f) * dirMov;
                }
                else
                {
                    // Retrocede mirando al jugador
                    dirPiernas = -dirMov;
                    reversa = true;
                }
            }
            else dirPiernas = dirMov;
        }
        else dirPiernas = dirApuntar;

        float yawObjetivo = Quaternion.LookRotation(dirPiernas).eulerAngles.y;
        float suavidad = rapidez > 0.35f ? 0.12f : 0.22f;
        yaw = Mathf.SmoothDampAngle(yaw, yawObjetivo, ref velYaw, suavidad);

        // ----- Piernas: quieto / caminar / correr -----
        // Si gira en el sitio, da pasitos en vez de rotar como estatua
        float pasitos = Mathf.Clamp01(Mathf.Abs(velYaw) / 220f) * 1.1f;
        float v = Mathf.Max(rapidez, pasitos);

        float wQuieto, wCaminar, wCorrer;
        if (v <= VEL_CAMINAR)
        {
            float t = v / VEL_CAMINAR;
            wQuieto = 1f - t; wCaminar = t; wCorrer = 0f;
        }
        else
        {
            float t = Mathf.Clamp01((v - VEL_CAMINAR) / (VEL_CORRER - VEL_CAMINAR));
            wQuieto = 0f; wCaminar = 1f - t; wCorrer = t;
        }
        piernas.SetInputWeight(0, wQuieto);
        piernas.SetInputWeight(1, wCaminar);
        piernas.SetInputWeight(2, wCorrer);

        float signo = reversa ? -1f : 1f;
        pCaminar.SetSpeed(signo * ritmo * Mathf.Clamp(v / VEL_CAMINAR, 0.75f, 1.45f));
        pCorrer.SetSpeed(signo * ritmo * Mathf.Clamp(v / VEL_CORRER, 0.8f, 1.3f));
        pQuieto.SetSpeed(ritmo);

        // ----- Torso: arma arriba cuando pelea -----
        float objetivoArriba = disparando ? 1f : (apuntando ? 0.9f : 0f);
        if (!disparando && rapidez > 3.5f) objetivoArriba = 0f; // corriendo: brazos de correr
        pesoArriba = Mathf.MoveTowards(pesoArriba, objetivoArriba, dt * 4f);
        capas.SetInputWeight(1, pesoArriba);
        pDisparar.SetSpeed(disparando ? ritmo : 0.35f); // apuntando sin disparar: casi quieto

        pesoApuntar = Mathf.MoveTowards(pesoApuntar, tieneObjetivo ? 1f : 0f, dt * 3f);
        // La correccion del canon solo cuando el arma ya esta arriba
        pesoAlinear = Mathf.MoveTowards(pesoAlinear, tieneObjetivo && pesoArriba > 0.5f ? 1f : 0f, dt * 4f);

    }

    void LateUpdate()
    {
        if (!Listo) return;

        // Girar el cuerpo completo (las piernas) hacia donde toca
        transform.rotation = Quaternion.Euler(0f, yaw, 0f) * desfase;

        if (muerto && inicioHundir > 0f && Time.time > inicioHundir)
        {
            // Hundirse en el piso en vez de desaparecer de golpe
            transform.position += Vector3.down * 0.5f * Time.deltaTime;
        }

        // Girar el torso hacia el jugador
        Vector3 haciaObjetivo = objetivo - transform.position;
        Vector3 plano = haciaObjetivo; plano.y = 0f;
        float giroDeseado = 0f, inclinacionDeseada = 0f;
        if (plano.sqrMagnitude > 0.04f)
        {
            giroDeseado = Mathf.Clamp(Mathf.DeltaAngle(yaw, Quaternion.LookRotation(plano).eulerAngles.y), -GIRO_MAX_TORSO - 15f, GIRO_MAX_TORSO + 15f);
            Transform pecho = chest != null ? chest : spine;
            if (pecho != null)
            {
                Vector3 desdePecho = objetivo - pecho.position;
                float horizontal = new Vector2(desdePecho.x, desdePecho.z).magnitude;
                inclinacionDeseada = Mathf.Clamp(Mathf.Atan2(desdePecho.y, horizontal) * Mathf.Rad2Deg, -35f, 35f);
            }
        }
        float s = 1f - Mathf.Exp(-12f * Time.deltaTime);
        giroTorso = Mathf.Lerp(giroTorso, giroDeseado * pesoApuntar, s);
        inclinacionTorso = Mathf.Lerp(inclinacionTorso, inclinacionDeseada * pesoApuntar, s);

        Transform[] huesos = { spine, chest, upperChest };
        int n = 0;
        foreach (Transform h in huesos) if (h != null) n++;
        if (n == 0) return;

        Vector3 derecha = Quaternion.Euler(0f, yaw + giroTorso, 0f) * Vector3.right;
        Vector3 adelante = Quaternion.Euler(0f, yaw + giroTorso, 0f) * Vector3.forward;

        // 1. Giro aproximado del torso hacia el jugador
        foreach (Transform h in huesos)
        {
            if (h == null) continue;
            Quaternion r = Quaternion.AngleAxis(giroTorso / n, Vector3.up)
                         * Quaternion.AngleAxis(-inclinacionTorso / n, derecha);
            h.rotation = r * h.rotation;
        }

        // 2. Correccion fina: mover el torso hasta que el CANON apunte al jugador
        //    (la animacion de Mixamo tiene el rifle un poco torcido)
        if (!muerto && rifle != null && pesoApuntar > 0.01f)
        {
            for (int iter = 0; iter < 3; iter++)
            {
                if (!rifle.EjeCanon(out Vector3 origen, out Vector3 dirCanon)) break;
                Vector3 deseada = objetivo - origen;
                if (deseada.sqrMagnitude < 0.25f) break;
                Quaternion delta = Quaternion.FromToRotation(dirCanon, deseada.normalized);
                delta.ToAngleAxis(out float angulo, out Vector3 eje);
                if (angulo > 180f) angulo -= 360f;
                if (Mathf.Abs(angulo) < 0.3f || float.IsNaN(eje.x)) break;
                angulo = Mathf.Clamp(angulo, -60f, 60f) * pesoAlinear;
                foreach (Transform h in huesos)
                {
                    if (h == null) continue;
                    h.rotation = Quaternion.AngleAxis(angulo / n, eje) * h.rotation;
                }
            }
        }

        // 3. Retroceso por los tiros recibidos (despues, para que se note)
        if (Mathf.Abs(golpePitch) + Mathf.Abs(golpeYaw) + Mathf.Abs(golpeRoll) > 0.05f)
        {
            foreach (Transform h in huesos)
            {
                if (h == null) continue;
                Quaternion r = Quaternion.AngleAxis(golpeYaw / n, Vector3.up)
                             * Quaternion.AngleAxis(-golpePitch / n, derecha)
                             * Quaternion.AngleAxis(golpeRoll / n, adelante);
                h.rotation = r * h.rotation;
            }
        }

        // La cabeza sigue un poquito al jugador
        if (cabeza != null && pesoApuntar > 0.01f && !muerto)
        {
            Vector3 dirCabeza = objetivo - cabeza.position;
            if (dirCabeza.sqrMagnitude > 0.01f)
            {
                Quaternion mirar = Quaternion.FromToRotation(adelante, dirCabeza.normalized);
                cabeza.rotation = Quaternion.Slerp(Quaternion.identity, mirar, 0.35f * pesoApuntar) * cabeza.rotation;
            }
        }
    }
}
