using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Unity.FPS.Gameplay;

// CUERPO COMPLETO DEL PROTAGONISTA
// El jugador ahora ES el protagonista: su modelo completo va pegado al Player,
// camina/corre con animaciones, se le ven las piernas al mirar hacia abajo y
// proyecta su sombra completa. La cabeza y los brazos no se dibujan para la camara
// (los brazos los pone BrazosProtagonista encima del arma), pero SI salen en la sombra.
// Para cinematicas: CuerpoProtagonista.Instancia.Animador / .Raiz / MostrarCompleto(true).
[DefaultExecutionOrder(1100)]   // despues de BrazosProtagonista: el cuerpo agarra el arma con sus propias manos
public class CuerpoProtagonista : MonoBehaviour
{
    public static CuerpoProtagonista Instancia;
    public static AnimationClip ClipQuieto, ClipCaminar, ClipCorrer;   // los pone el GestorRondas
    public static AnimationClip ClipCaminarCine;                       // caminata imponente para cinematicas (opcional, de Mixamo)
    public static bool Cinematico;                                     // lo prende la cinematica
    public static float ArmaDescanso;                                  // 1 = fusil abajo, en descanso (cinematica); 0 = normal
    public static float AcomodarHasta = -1f;                           // hasta este momento todo se pone de una (sin transiciones)
    float descansoSuave;
    public static float VelocidadClipCine = 1f;                        // ajuste de velocidad de esa caminata

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reiniciar() { Instancia = null; sinManilla.Clear(); CamarasConCuerpo.Clear(); }

    public Animator Animador { get; private set; }
    public Transform Raiz { get; private set; }

    const float AlturaCabeza = 1.56f;   // la camara del jugador va a 1.62
    const float CorrerAtras = 0.05f;   // negativo = un poquito adelante, para verse las piernas al mirar abajo
    public const int CapaCompleto = 28;
    public static readonly HashSet<Camera> CamarasConCuerpo = new HashSet<Camera>();   // camaras que SI ven el cuerpo (tercera persona)  // capa que la camara del jugador no ve (la ve la vista Scene y las cinematicas)

    PlayerCharacterController jugador;
    readonly List<SkinnedMeshRenderer> visibles = new List<SkinnedMeshRenderer>();
    readonly List<SkinnedMeshRenderer> sombras = new List<SkinnedMeshRenderer>();
    readonly List<SkinnedMeshRenderer> enteros = new List<SkinnedMeshRenderer>();
    float proximoCulling;
    readonly List<Mesh> mallasCompletas = new List<Mesh>();
    readonly List<Mesh> mallasCuerpo = new List<Mesh>();
    PlayableGraph grafo;
    AnimationMixerPlayable mezcla;
    AnimationClipPlayable[] entradas = new AnimationClipPlayable[4];
    float pesoCine;
    float velSuave;
    bool completo;

    public static CuerpoProtagonista Crear(GameObject modelo)
    {
        if (modelo == null) return null;
        PlayerCharacterController p = FindAnyObjectByType<PlayerCharacterController>();
        if (p == null) return null;
        CuerpoProtagonista c = p.GetComponent<CuerpoProtagonista>();
        if (c == null) c = p.gameObject.AddComponent<CuerpoProtagonista>();
        c.Armar(modelo, p);
        return c;
    }

    void Armar(GameObject modelo, PlayerCharacterController p)
    {
        if (Raiz != null) return;
        jugador = p;
        Instancia = this;

        GameObject g = Instantiate(modelo);
        g.name = "CuerpoProtagonista";
        foreach (MonoBehaviour mb in g.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
        foreach (Collider col in g.GetComponentsInChildren<Collider>(true)) Destroy(col);
        Raiz = g.transform;
        Raiz.SetParent(transform, false);
        Raiz.localPosition = Vector3.zero;
        Raiz.localRotation = Quaternion.identity;

        Animador = g.GetComponentInChildren<Animator>(true);
        if (Animador == null || !Animador.isHuman) { Debug.LogWarning("[COD2] Cuerpo del protagonista: no es humanoide"); Destroy(g); return; }
        Animador.applyRootMotion = false;
        Animador.runtimeAnimatorController = null;
        Animador.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        Transform cabeza = Animador.GetBoneTransform(HumanBodyBones.Head);

        foreach (Transform t in g.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = gameObject.layer;
        foreach (MeshRenderer mr in g.GetComponentsInChildren<MeshRenderer>(true)) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;

        // Que se quita para la camara: cabeza (con sombrero) y brazos
        HashSet<Transform> quitar = new HashSet<Transform>();
        foreach (HumanBodyBones hb in new[] { HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm })
        {
            Transform t = Animador.GetBoneTransform(hb);
            if (t != null) foreach (Transform x in t.GetComponentsInChildren<Transform>(true)) quitar.Add(x);
        }

        foreach (SkinnedMeshRenderer smr in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            smr.updateWhenOffscreen = true;
            Mesh completa = smr.sharedMesh;
            Mesh cuerpo = RecortarMalla(smr, quitar, false, "_Cuerpo");
            if (cuerpo == null) continue;
            // Sombra: misma malla completa, mismos huesos, solo sombra
            GameObject gs = new GameObject(smr.name + "_Sombra");
            gs.layer = smr.gameObject.layer;
            gs.transform.SetParent(smr.transform.parent, false);
            gs.transform.localPosition = smr.transform.localPosition;
            gs.transform.localRotation = smr.transform.localRotation;
            gs.transform.localScale = smr.transform.localScale;
            SkinnedMeshRenderer s = gs.AddComponent<SkinnedMeshRenderer>();
            s.sharedMesh = completa;
            s.bones = smr.bones;
            s.rootBone = smr.rootBone;
            s.sharedMaterials = smr.sharedMaterials;
            s.updateWhenOffscreen = true;
            s.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;

            // Copia entera (con cabeza y brazos) en una capa que la camara del jugador no dibuja:
            // asi en la vista Scene y en cinematicas se ve el protagonista completo
            GameObject ge = Instantiate(gs, gs.transform.parent);
            ge.name = smr.name + "_Completo";
            ge.layer = CapaCompleto;
            SkinnedMeshRenderer e = ge.GetComponent<SkinnedMeshRenderer>();
            e.bones = smr.bones;
            e.rootBone = smr.rootBone;
            e.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            enteros.Add(e);

            smr.sharedMesh = cuerpo;
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            smr.enabled = false;   // en primera persona no se ve el cuerpo (solo su sombra)
            visibles.Add(smr); sombras.Add(s);
            mallasCompletas.Add(completa); mallasCuerpo.Add(cuerpo);
        }

        ArmarAnimaciones();
        Ajustar();
        if (GetComponent<VistaTerceraPersona>() == null) gameObject.AddComponent<VistaTerceraPersona>();

        string info = "";
        foreach (SkinnedMeshRenderer v in visibles) info += v.name + " tris=" + (v.sharedMesh != null ? v.sharedMesh.triangles.Length / 3 : 0) + " capa=" + v.gameObject.layer + " ";
        Transform pie = Animador.GetBoneTransform(HumanBodyBones.LeftFoot);
        Debug.Log("[COD2] Cuerpo del protagonista: escala=" + Raiz.lossyScale.x.ToString("0.000") + " cabeza=" + (cabeza != null ? transform.InverseTransformPoint(cabeza.position).ToString("F2") : "?")
            + " pie=" + (pie != null ? transform.InverseTransformPoint(pie.position).ToString("F2") : "?") + " mallas=" + visibles.Count + " " + info
            + " clips=" + (ClipQuieto != null) + "/" + (ClipCaminar != null) + "/" + (ClipCorrer != null));
    }

    void ArmarAnimaciones()
    {
        grafo = PlayableGraph.Create("CuerpoProtagonista");
        grafo.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        mezcla = AnimationMixerPlayable.Create(grafo, 4);
        AnimationClip[] clips = { ClipQuieto, ClipCaminar, ClipCorrer, ClipCaminarCine != null ? ClipCaminarCine : ClipCaminar };
        for (int i = 0; i < 4; i++)
        {
            AnimationClip c = clips[i] != null ? clips[i] : (ClipQuieto != null ? ClipQuieto : (ClipCaminar != null ? ClipCaminar : ClipCorrer));
            if (c == null) continue;
            entradas[i] = AnimationClipPlayable.Create(grafo, c);
            entradas[i].SetApplyFootIK(true);
            grafo.Connect(entradas[i], 0, mezcla, i);
            mezcla.SetInputWeight(i, i == 0 ? 1f : 0f);
        }
        AnimationPlayableOutput salida = AnimationPlayableOutput.Create(grafo, "Cuerpo", Animador);
        salida.SetSourcePlayable(mezcla);
        grafo.Play();
    }

    float baseY;
    float atrasSuave, ultimoYaw, giroSuave;
    // Locomocion fina (cadera, agacharse, saltos, pies en el piso)
    float yawCadera, agacheSuave, aireSuave, caida, velYAnterior, offPieI, offPieD, offPelvis, inclinacion;
    bool estabaEnSuelo = true;
    float barrida;
    float fasePaso, zancadaSuave = 0.9f;
    readonly float[] pitchPieBuf = new float[2];
    Vector3 dirPaso;
    MovimientoAvanzado movimiento;
    Transform cadera;
    Vector3 caderaLocal;
    Transform[] huesosEsq;
    Vector3[] posEsq;

    // El esqueleto vuelve a sus largos originales: de la animacion solo quedan los giros
    void RestaurarLargos()
    {
        if (huesosEsq == null) return;
        for (int i = 0; i < huesosEsq.Length; i++) if (huesosEsq[i] != null) huesosEsq[i].localPosition = posEsq[i];
    }

    // Tamaño y altura con la pose ya animada: pies en el piso y cabeza un poco debajo de la camara
    void Ajustar()
    {
        Transform cabeza = Animador.GetBoneTransform(HumanBodyBones.Head);
        Transform pieI = Animador.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform pieD = Animador.GetBoneTransform(HumanBodyBones.RightFoot);
        if (cabeza == null || pieI == null) return;
        // Las animaciones del soldado traen la cadera en otra escala (la mandan a kilometros):
        // del movimiento solo se usan los giros; la cadera se queda en su sitio
        cadera = Animador.GetBoneTransform(HumanBodyBones.Hips);
        if (cadera != null)
        {
            caderaLocal = cadera.localPosition;
            huesosEsq = cadera.GetComponentsInChildren<Transform>(true);
            posEsq = new Vector3[huesosEsq.Length];
            for (int i = 0; i < huesosEsq.Length; i++) posEsq[i] = huesosEsq[i].localPosition;
        }
        // Tamaño: medido en la pose de rigging (sin animar). La herramienta ya lo deja de tamaño real,
        // asi que aqui solo se corrige un poquito (nunca escalas raras que deforman la malla)
        float altoT = transform.InverseTransformPoint(cabeza.position).y - transform.InverseTransformPoint(pieI.position).y;
        float factor = altoT > 1e-5f ? (AlturaCabeza - 0.08f) / altoT : 1f;
        if (factor > 0.5f && factor < 2f) Raiz.localScale *= factor;
        else Debug.LogWarning("[COD2] El protagonista tiene un tamaño raro (alto " + altoT + "): corran Herramientas > Preparar protagonista");
        // Altura: con las piernas ESTIRADAS (pose de rigging). Si se mide con la animacion del soldado
        // (rodillas dobladas) el cuerpo queda bajito y parece que camina agachado.
        float pies = Mathf.Min(transform.InverseTransformPoint(pieI.position).y, pieD != null ? transform.InverseTransformPoint(pieD.position).y : 999f) + 0.03f;
        if (grafo.IsValid()) grafo.Evaluate(0f);
        RestaurarLargos();
        baseY = Raiz.localPosition.y + (0.08f - pies);
        Debug.Log("[COD2] Cuerpo: alto en pose T=" + altoT.ToString("0.000") + " factor=" + factor.ToString("0.000") + " escala local=" + Raiz.localScale.x.ToString("0.0000")
            + " alto animado=" + (transform.InverseTransformPoint(cabeza.position).y - pies).ToString("0.000"));
        Raiz.localPosition = new Vector3(0f, baseY, -CorrerAtras);
    }

    void Update()
    {
        if (Raiz == null || !grafo.IsValid() || jugador == null) return;
        if (Time.unscaledTime >= proximoCulling)
        {
            proximoCulling = Time.unscaledTime + 1f;
            QuitarCapaDeCamaras();
        }
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        Vector3 v = jugador.CharacterVelocity; v.y = 0f;
        Vector3 vl = transform.InverseTransformDirection(v);
        velSuave = Mathf.Lerp(velSuave, v.magnitude, 1f - Mathf.Exp(-10f * dt));
        atrasSuave = Mathf.Lerp(atrasSuave, vl.z < -0.3f * v.magnitude && v.magnitude > 0.3f ? 1f : 0f, 1f - Mathf.Exp(-8f * dt));

        // Girar en el sitio: pasitos cortos cuando el jugador voltea rapido estando quieto
        float yaw = transform.eulerAngles.y;
        float giro = Mathf.Abs(Mathf.DeltaAngle(ultimoYaw, yaw)) / dt;
        ultimoYaw = yaw;
        giroSuave = Mathf.Lerp(giroSuave, giro, 1f - Mathf.Exp(-6f * dt));
        float pasitos = velSuave < 0.6f ? Mathf.Clamp01((giroSuave - 45f) / 150f) * 0.6f : 0f;

        // 0 = quieto, 2.5 = caminar, 6+ = correr (hacia atras no se corre)
        float wCam = Mathf.Max(Mathf.Clamp01(velSuave / 2.2f), pasitos) * (1f - Mathf.Clamp01(barrida * 1.5f));   // deslizandose: piernas quietas
        float wCor = Mathf.Clamp01((velSuave - 3.2f) / 2.5f) * (1f - atrasSuave);
        // En la cinematica: la caminata imponente reemplaza a la normal
        pesoCine = Mathf.MoveTowards(pesoCine, Cinematico && entradas[3].IsValid() ? 1f : 0f, dt * 2f);
        // La caminata de la cinematica entra completa apenas camina (mezclada con la pose quieta, los pasos
        // se achicaban y parecia que llevaba las piernas pegadas)
        float wCine = Mathf.Clamp01(velSuave / 0.7f) * pesoCine;
        pesoCaminataCine = wCine;
        float wNormal = wCam * (1f - pesoCine);
        mezcla.SetInputWeight(0, Mathf.Max(0f, 1f - wNormal - wCine));
        mezcla.SetInputWeight(1, wNormal * (1f - wCor));
        mezcla.SetInputWeight(2, wNormal * wCor);
        mezcla.SetInputWeight(3, wCine);
        if (entradas[3].IsValid())
            entradas[3].SetSpeed(VelocidadClipCine * (ClipCaminarCine != null ? Mathf.Clamp(velSuave / 1.4f, 0.6f, 1.4f) : Mathf.Clamp(velSuave / 1.6f, 0.5f, 1.2f)));
        float sentido = atrasSuave > 0.5f ? -1f : 1f;
        if (entradas[1].IsValid()) entradas[1].SetSpeed(sentido * Mathf.Clamp(Mathf.Max(velSuave, pasitos * 2f) / 1.6f, 0.6f, 1.7f));
        if (entradas[2].IsValid()) entradas[2].SetSpeed(Mathf.Clamp(velSuave / 5.5f, 0.85f, 1.4f));

        Vector3 lp = Raiz.localPosition;
        lp.y = baseY;
        lp.z = -CorrerAtras;
        Raiz.localPosition = lp;
    }

    // Los brazos del cuerpo completo (los que salen en la vista Scene, en la sombra y para los demas)
    // van a agarrar el arma: las manos van donde estan las de primera persona y los dedos igual.
    void LateUpdate()
    {
        RestaurarLargos();
        if (Raiz == null || Animador == null || completo) return;
        Locomocion();
        BrazosProtagonista bp = BrazosProtagonista.Activo;
        if (bp == null || bp.AnimP == null || bp.UltimoCuadro != Time.frameCount)
        {
            // Un momento sin arma (cambiando de arma): sostener la ultima pose de brazos
            if (Time.time - ultimoValido < 0.6f) { BrazoAlArma(null, true); BrazoAlArma(null, false); }
            LimpiarCopias();
            return;
        }
        ultimoValido = Time.time;
        // Torso y cabeza siguen hacia donde mira el jugador (arriba/abajo)
        if (jugador.PlayerCamera != null)
        {
            float pitch = jugador.PlayerCamera.transform.localEulerAngles.x;
            if (pitch > 180f) pitch -= 360f;
            Vector3 eje = transform.right;
            foreach (HumanBodyBones hb in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest })
            {
                Transform t = Animador.GetBoneTransform(hb);
                if (t != null) t.rotation = Quaternion.AngleAxis(pitch * 0.22f, eje) * t.rotation;
            }
            Transform cab = Animador.GetBoneTransform(HumanBodyBones.Head);
            if (cab != null) cab.rotation = Quaternion.AngleAxis(pitch * 0.35f, eje) * cab.rotation;
        }

        // El modelo de brazos esta acomodado respecto a SU camara: pasarlo a donde estan los ojos del cuerpo
        Transform ojo = jugador.PlayerCamera != null ? jugador.PlayerCamera.transform : null;
        mapa = Matrix4x4.identity;
        // Los brazos de primera persona son mas grandes que una persona (se ven bien porque van pegados a la camara).
        // Se encoge todo alrededor del ojo en la misma proporcion: brazos del cuerpo / brazos de primera persona
        float esc = LargoBrazo(Animador) / Mathf.Max(0.001f, LargoBrazo(bp.AnimP));
        if (esc < 0.05f || esc > 5f) esc = 1f;
        if (ojo != null && bp.NodoCamara != null)
            mapa = Matrix4x4.TRS(ojo.position + ojo.rotation * new Vector3(0.04f, -0.02f, AdelanteArma), ojo.rotation, Vector3.one * esc) * Matrix4x4.TRS(bp.NodoCamara.position, bp.NodoCamara.rotation, Vector3.one).inverse;
        // Fusil en descanso (cinematica): el arma baja y cruza el cuerpo, apuntando al piso adelante
        descansoSuave = Time.time < AcomodarHasta ? Mathf.Clamp01(ArmaDescanso) : Mathf.MoveTowards(descansoSuave, Mathf.Clamp01(ArmaDescanso), Time.deltaTime * 1.5f);
        if (descansoSuave > 0.001f && ojo != null)
        {
            float wd = descansoSuave * descansoSuave * (3f - 2f * descansoSuave);
            Vector3 frentePlano = Vector3.ProjectOnPlane(ojo.forward, Vector3.up).normalized;
            // Pivote en el pecho, cerca del cuerpo: el fusil baja y se recoge (las manos lo alcanzan sin estirarse)
            Vector3 pivote = ojo.position + Vector3.down * 0.22f + frentePlano * 0.04f;
            Quaternion q = Quaternion.Slerp(Quaternion.identity, Quaternion.AngleAxis(-14f, Vector3.up) * Quaternion.AngleAxis(30f, ojo.right), wd);
            mapa = Matrix4x4.Translate(-frentePlano * (AdelanteArma * 0.6f * wd)) * mapa;   // mas pegado al cuerpo
            mapa = Matrix4x4.TRS(pivote, q, Vector3.one) * Matrix4x4.Translate(-pivote) * mapa;
        }
        giroMapa = mapa.rotation;

        // Cinematica con caminata de Mixamo y fusil en descanso: los brazos los pone la animacion
        // (que ya camina con un fusil y se mece natural); el arma se pega a la mano derecha.
        // Solo mientras camina con la animacion de Mixamo; quieto (al arrancar y al llegar) agarra el fusil con las manos
        float objAnim = Cinematico && ClipCaminarCine != null ? Mathf.Clamp01(pesoCaminataCine) * Mathf.Clamp01(ArmaDescanso) : 0f;
        brazosAnim = Mathf.MoveTowards(brazosAnim, objAnim, Time.deltaTime * 1.5f);
        float wAnim = brazosAnim * brazosAnim * (3f - 2f * brazosAnim);
        if (wAnim > 0.001f) GuardarBrazosAnim();

        BrazoAlArma(bp.AnimP, true);
        BrazoAlArma(bp.AnimP, false);

        if (wAnim > 0.001f) MezclarBrazosAnim(wAnim);
        // El arma sigue a la mano derecha REAL (por si la mano no llego exacto, o la puso la animacion)
        corrArma = Matrix4x4.identity;
        Transform manoDer = Animador.GetBoneTransform(HumanBodyBones.RightHand);
        if (manoDer != null && tieneObj[1])
        {
            Vector3 tPos = transform.TransformPoint(objPos[1]);
            Quaternion tRot = transform.rotation * objRot[1];
            corrArma = Matrix4x4.TRS(manoDer.position, manoDer.rotation, Vector3.one) * Matrix4x4.TRS(tPos, tRot, Vector3.one).inverse;
        }
        DibujarArma(bp);
        LimpiarCopias();
    }

    // ---------------------------------------------------------------
    // Locomocion: cadera hacia donde camina (de lado / atras), agacharse doblando rodillas,
    // rebote al caminar, aterrizaje, piernas recogidas en el aire, respiracion,
    // inclinacion al correr de lado y pies apoyados en el piso (escaleras, el cerro).
    // ---------------------------------------------------------------
    void Locomocion()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || cadera == null || jugador == null) return;
        // Cinematica con caminata de Mixamo: se usa TAL CUAL (sin pasos calculados ni ajustes de cadera/piernas)
        if (Cinematico && ClipCaminarCine != null && pesoCine > 0.5f) return;
        Transform musloI = Animador.GetBoneTransform(HumanBodyBones.LeftUpperLeg), rodI = Animador.GetBoneTransform(HumanBodyBones.LeftLowerLeg), pieI = Animador.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform musloD = Animador.GetBoneTransform(HumanBodyBones.RightUpperLeg), rodD = Animador.GetBoneTransform(HumanBodyBones.RightLowerLeg), pieD = Animador.GetBoneTransform(HumanBodyBones.RightFoot);
        if (musloI == null || rodI == null || pieI == null || musloD == null || rodD == null || pieD == null) return;
        Transform columna = Animador.GetBoneTransform(HumanBodyBones.Spine), pecho = Animador.GetBoneTransform(HumanBodyBones.Chest);
        Vector3 arriba = transform.up;
        float k = 1f - Mathf.Exp(-10f * dt);

        Vector3 v = jugador.CharacterVelocity;
        Vector3 vl = transform.InverseTransformDirection(v); vl.y = 0f;
        float vel = vl.magnitude;
        // En la cinematica el control del jugador esta apagado y no sabe si pisa el suelo: se da por hecho que si
        bool suelo = jugador.IsGrounded || Cinematico || !jugador.enabled;

        // 1) Cadera hacia donde se mueve (de lado o hacia atras); el torso sigue mirando al frente
        float objYaw = 0f;
        if (vel > 0.5f && suelo)
        {
            float ang = Mathf.Atan2(vl.x, vl.z) * Mathf.Rad2Deg;
            if (Mathf.Abs(ang) > 100f) ang = Mathf.DeltaAngle(0f, ang + 180f);   // hacia atras: piernas de frente, caminando al reves
            objYaw = Mathf.Clamp(ang, -60f, 60f);
        }
        yawCadera = Mathf.Lerp(yawCadera, objYaw, 1f - Mathf.Exp(-7f * dt));
        cadera.rotation = Quaternion.AngleAxis(yawCadera, arriba) * cadera.rotation;
        if (columna != null) columna.rotation = Quaternion.AngleAxis(-yawCadera * 0.55f, arriba) * columna.rotation;
        if (pecho != null) pecho.rotation = Quaternion.AngleAxis(-yawCadera * 0.45f, arriba) * pecho.rotation;

        // 2) Inclinacion al correr de lado y un poco hacia adelante al correr
        float objIncl = Mathf.Clamp(-vl.x * 1.6f, -8f, 8f);
        inclinacion = Mathf.Lerp(inclinacion, objIncl, k);
        if (columna != null)
        {
            columna.rotation = Quaternion.AngleAxis(inclinacion, transform.forward) * columna.rotation;
            columna.rotation = Quaternion.AngleAxis(Mathf.Clamp01((vel - 3f) / 3f) * 6f, transform.right) * columna.rotation;
        }

        // 2b) Caminata imponente (cinematica): pecho afuera, cabeza en alto, hombros que se mecen
        if (pesoCine > 0.01f)
        {
            float cicloCine = 0f;
            if (entradas[3].IsValid() && entradas[3].GetAnimationClip() != null)
            {
                AnimationClip cc = entradas[3].GetAnimationClip();
                cicloCine = (float)(entradas[3].GetTime() % cc.length) / Mathf.Max(0.01f, cc.length);
            }
            float mov = Mathf.Clamp01(vel / 1f) * pesoCine;
            if (columna != null) columna.rotation = Quaternion.AngleAxis(-5f * pesoCine, transform.right) * columna.rotation;   // erguido
            if (pecho != null)
            {
                pecho.rotation = Quaternion.AngleAxis(-4f * pesoCine, transform.right) * pecho.rotation;                     // pecho afuera
                pecho.rotation = Quaternion.AngleAxis(Mathf.Sin(cicloCine * Mathf.PI * 2f) * 6f * mov, arriba) * pecho.rotation; // hombros se mecen
            }
            Transform cabC = Animador.GetBoneTransform(HumanBodyBones.Head);
            if (cabC != null) cabC.rotation = Quaternion.AngleAxis(-6f * pesoCine, transform.right) * cabC.rotation;        // cabeza en alto
        }

        // 3) Respiracion cuando esta quieto
        float quieto = 1f - Mathf.Clamp01(vel / 1.5f);
        if (pecho != null) pecho.rotation = Quaternion.AngleAxis(Mathf.Sin(Time.time * 1.7f) * 1.3f * quieto, transform.right) * pecho.rotation;

        // 4) Estado: agachado, en el aire, aterrizaje
        agacheSuave = Mathf.Lerp(agacheSuave, jugador.IsCrouching ? 1f : 0f, k);
        aireSuave = Mathf.Lerp(aireSuave, suelo ? 0f : 1f, 1f - Mathf.Exp(-12f * dt));
        if (suelo && !estabaEnSuelo) caida = Mathf.Clamp01(-velYAnterior / 9f);
        estabaEnSuelo = suelo;
        velYAnterior = v.y;
        caida = Mathf.MoveTowards(caida, 0f, dt * 3.5f);

        // 5) Rebote al caminar/correr (dos pasos por ciclo)
        float bob = 0f;
        for (int i = 1; i <= 2; i++)
        {
            if (!entradas[i].IsValid()) continue;
            AnimationClip c = entradas[i].GetAnimationClip();
            if (c == null || c.length <= 0f) continue;
            float t = (float)(entradas[i].GetTime() % c.length) / c.length;
            bob += (0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 4f)) * (i == 1 ? 0.012f : 0.035f) * mezcla.GetInputWeight(i);
        }

        // Pies como los dejo la animacion (antes de bajar la cadera)
        Vector3 fI = pieI.position, fD = pieD.position;
        Quaternion qI = pieI.rotation, qD = pieD.rotation;

        // 6) Pies sobre el piso de verdad
        float baseMundo = transform.position.y;
        float gI = 0f, gD = 0f;
        if (suelo)
        {
            gI = AlturaPiso(fI, baseMundo);
            gD = AlturaPiso(fD, baseMundo);
        }
        offPieI = Mathf.Lerp(offPieI, gI, 1f - Mathf.Exp(-14f * dt));
        offPieD = Mathf.Lerp(offPieD, gD, 1f - Mathf.Exp(-14f * dt));
        offPelvis = Mathf.Lerp(offPelvis, Mathf.Clamp(Mathf.Min(0f, Mathf.Min(gI, gD)), -0.12f, 0f), 1f - Mathf.Exp(-10f * dt));

        // Barrida (deslizarse): peso suave de 0 a 1
        if (movimiento == null) movimiento = jugador.GetComponent<MovimientoAvanzado>();
        float objBarrida = movimiento != null && movimiento.Deslizando ? 1f : 0f;
        barrida = Mathf.MoveTowards(barrida, objBarrida, dt * (objBarrida > barrida ? 7f : 3.5f));
        float wb = barrida * barrida * (3f - 2f * barrida);   // suavizado
        if (wb > 0.001f)
        {
            // Cadera de lado (como en el COD) y torso echado hacia atras
            // Cadera un poco de lado y caida hacia la izquierda (se apoya en ese lado), torso hacia atras
            cadera.rotation = Quaternion.AngleAxis(-15f * wb, arriba) * cadera.rotation;
            cadera.rotation = Quaternion.AngleAxis(10f * wb, transform.forward) * cadera.rotation;
            if (columna != null)
            {
                columna.rotation = Quaternion.AngleAxis(15f * wb * 0.6f, arriba) * columna.rotation;   // el torso sigue al frente
                columna.rotation = Quaternion.AngleAxis(-8f * wb, transform.forward) * columna.rotation; // enderezar el ladeo arriba
                columna.rotation = Quaternion.AngleAxis(-16f * wb, transform.right) * columna.rotation;  // echado hacia atras
            }
            if (pecho != null) pecho.rotation = Quaternion.AngleAxis(15f * wb * 0.4f, arriba) * pecho.rotation;
            Transform cabezaB = Animador.GetBoneTransform(HumanBodyBones.Head);
            if (cabezaB != null) cabezaB.rotation = Quaternion.AngleAxis(12f * wb, transform.right) * cabezaB.rotation;   // mirando al frente, no al cielo
        }

        // 7) Bajar la cadera: agachado, aterrizaje, rebote, piso desparejo, barrida
        float bajar = agacheSuave * 0.45f * (1f - wb) + caida * 0.12f * (1f - wb) + bob * (1f - wb) - offPelvis * (1f - wb) + wb * 0.5f;
        cadera.position -= arriba * bajar;
        if (columna != null && agacheSuave > 0.01f) columna.rotation = Quaternion.AngleAxis(agacheSuave * 14f * (1f - wb), transform.right) * columna.rotation;

        // 8) Piernas: los pies se quedan en el piso (las rodillas se doblan); en el aire se recogen
        Vector3 recoger = arriba * (aireSuave * 0.22f * (1f - wb));
        Vector3 rodillaAdelante = transform.forward * 0.6f;
        // Pies apoyados en el piso de verdad: el que esta abajo toca el suelo y el otro se levanta lo que
        // diga la animacion. Asi las piernas quedan estiradas (antes la animacion del soldado lo dejaba medio agachado)
        float minY = Mathf.Min(fI.y, fD.y);
        float enSuelo = (1f - aireSuave) * (1f - wb);
        Vector3 fIp = new Vector3(fI.x, Mathf.Lerp(fI.y, baseMundo + 0.05f + Mathf.Min(fI.y - minY, 0.25f), enSuelo), fI.z);
        Vector3 fDp = new Vector3(fD.x, Mathf.Lerp(fD.y, baseMundo + 0.05f + Mathf.Min(fD.y - minY, 0.25f), enSuelo), fD.z);
        Vector3 objI = fIp + arriba * offPieI + recoger, objD = fDp + arriba * offPieD + recoger * 0.7f;

        Vector3 pistaI = rodI.position + rodillaAdelante, pistaD = rodD.position + rodillaAdelante;
        if (wb > 0.001f)
        {
            // Pierna derecha estirada hacia adelante (talon en el piso), la izquierda doblada debajo del cuerpo
            Vector3 piso = new Vector3(cadera.position.x, baseMundo, cadera.position.z);
            Vector3 adelanteB = transform.forward, ladoB = transform.right;
            // La pierna de adelante con la rodilla un poquito doblada; la de atras recogida, con la rodilla al piso
            Vector3 pieAdelante = piso + adelanteB * 0.72f + ladoB * 0.12f + arriba * 0.08f;
            Vector3 pieDoblado = piso - adelanteB * 0.18f - ladoB * 0.12f + arriba * 0.05f;
            objD = Vector3.Lerp(objD, pieAdelante, wb);
            objI = Vector3.Lerp(objI, pieDoblado, wb);
            pistaD = Vector3.Lerp(pistaD, cadera.position + adelanteB * 0.5f + arriba * 0.5f, wb);
            pistaI = Vector3.Lerp(pistaI, cadera.position + adelanteB * 0.25f - ladoB * 0.5f - arriba * 0.2f, wb);
        }

        // Caminata calculada aqui (la animacion del soldado camina agachado). Se parece a una caminata real:
        // apoyo con la rodilla apenas flexionada, el pie que pasa se levanta y dobla la rodilla, la cadera
        // sube y baja y se mece hacia el pie de apoyo, y el pie entra de talon y sale de punta.
        // Si hay una caminata de Mixamo para la cinematica, esa manda (se ve mas natural).
        Vector3 velPlano = new Vector3(v.x, 0f, v.z);
        float wPaso = Mathf.Clamp01(velPlano.magnitude / 0.8f) * (1f - wb) * (1f - agacheSuave) * enSuelo;
        if (ClipCaminarCine != null) wPaso *= 1f - pesoCine;
        if (velPlano.magnitude > 0.05f)
        {
            float zancada = Mathf.Clamp(velPlano.magnitude * 0.5f + 0.55f, 0.7f, 1.4f);
            fasePaso += Mathf.PI * 2f * (velPlano.magnitude / zancada) * dt;
            dirPaso = Vector3.Slerp(dirPaso.sqrMagnitude > 0.5f ? dirPaso : velPlano.normalized, velPlano.normalized, 1f - Mathf.Exp(-10f * dt));
            zancadaSuave = Mathf.Lerp(zancadaSuave, zancada, 1f - Mathf.Exp(-5f * dt));
        }
        float[] pitchPie = pitchPieBuf; pitchPie[0] = pitchPie[1] = 0f;
        if (wPaso > 0.001f)
        {
            Vector3 ladoP = Vector3.Cross(Vector3.up, dirPaso).normalized;   // derecha de la direccion de marcha
            // Cadera: baja cuando los pies estan abiertos, sube a mitad del paso; se mece hacia el pie de apoyo
            float abierto = Mathf.Abs(Mathf.Cos(fasePaso));
            cadera.position += (-arriba * (0.028f * abierto) + ladoP * (-0.022f * Mathf.Cos(fasePaso))) * wPaso;
            cadera.rotation = Quaternion.AngleAxis(Mathf.Cos(fasePaso) * 5f * wPaso, arriba) * cadera.rotation;   // la cadera gira con el paso
            Vector3 centro = new Vector3(cadera.position.x, baseMundo, cadera.position.z);
            for (int pie = 0; pie < 2; pie++)
            {
                float f = fasePaso + (pie == 0 ? 0f : Mathf.PI);
                float c = Mathf.Cos(f), sn = Mathf.Sin(f);
                bool pasando = sn < 0f;                                        // este pie va por el aire hacia adelante
                float avance = c * zancadaSuave * 0.5f;
                float alzar = pasando ? Mathf.Sin(-sn * Mathf.PI * 0.5f) * 0.15f : 0f;
                float flexApoyo = pasando ? 0f : 0.025f;                           // rodilla apenas flexionada al apoyar
                Vector3 p = centro + dirPaso * avance + ladoP * (pie == 0 ? -0.095f : 0.095f) + arriba * (0.05f + alzar + flexApoyo);
                p += arriba * (pie == 0 ? offPieI : offPieD);
                if (pie == 0) objI = Vector3.Lerp(objI, p, wPaso); else objD = Vector3.Lerp(objD, p, wPaso);
                // Talon-punta: adelante la punta sube, atras la punta empuja
                pitchPie[pie] = (pasando ? -12f * Mathf.Clamp01(c + 0.3f) : -c * 14f) * wPaso;
            }
            // La rodilla del pie que pasa se dobla hacia adelante (la pista empuja la rodilla al frente)
            pistaI += dirPaso * 0.3f * wPaso;
            pistaD += dirPaso * 0.3f * wPaso;
        }
        Pierna(musloI, rodI, pieI, objI, pistaI);
        Pierna(musloD, rodD, pieD, objD, pistaD);
        pieI.rotation = Quaternion.AngleAxis(pitchPie[0], transform.right) * (wb > 0.001f ? Quaternion.AngleAxis(30f * wb, transform.right) * qI : qI);   // pie de atras estirado
        pieD.rotation = Quaternion.AngleAxis(pitchPie[1], transform.right) * (wb > 0.001f ? Quaternion.AngleAxis(-30f * wb, transform.right) * qD : qD);  // punta del pie hacia arriba
    }

    readonly RaycastHit[] golpesPiso = new RaycastHit[8];
    float AlturaPiso(Vector3 pie, float baseMundo)
    {
        Vector3 desde = new Vector3(pie.x, baseMundo + 0.55f, pie.z);
        int n = Physics.RaycastNonAlloc(desde, Vector3.down, golpesPiso, 1.1f, ~0, QueryTriggerInteraction.Ignore);
        float mejor = float.MaxValue; float y = baseMundo;
        for (int i = 0; i < n; i++)
        {
            Collider c = golpesPiso[i].collider;
            if (c == null || c.transform.IsChildOf(jugador.transform)) continue;
            if (golpesPiso[i].distance < mejor) { mejor = golpesPiso[i].distance; y = golpesPiso[i].point.y; }
        }
        return Mathf.Clamp(y - baseMundo, -0.35f, 0.35f);
    }

    // IK de dos huesos (muslo-rodilla-pie) con los largos reales
    static void Pierna(Transform a, Transform b, Transform c, Vector3 objetivo, Vector3 pista)
    {
        float l1 = Vector3.Distance(a.position, b.position), l2 = Vector3.Distance(b.position, c.position);
        Vector3 S = a.position;
        Vector3 dir = objetivo - S;
        float d = dir.magnitude;
        if (d < 1e-4f) return;
        dir /= d;
        d = Mathf.Clamp(d, Mathf.Abs(l1 - l2) + 0.001f, (l1 + l2) * 0.999f);
        float x = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - x * x));
        Vector3 haciaPista = Vector3.ProjectOnPlane(pista - S, dir);
        if (haciaPista.sqrMagnitude < 1e-8f) return;
        Vector3 codo = S + dir * x + haciaPista.normalized * h;
        Vector3 fin = S + dir * d;
        a.rotation = Quaternion.FromToRotation(b.position - S, codo - S) * a.rotation;
        b.rotation = Quaternion.FromToRotation(c.position - b.position, fin - codo) * b.rotation;
    }

    // Copia del arma que se ve desde afuera (vista Scene, cinematicas y sombra):
    // la de primera persona va en su propia capa y no la ven las demas camaras
    bool avisoArma;
    bool completoOculto;
    class Copia { public GameObject go; public MeshFilter mf; public MeshRenderer mr; public int cuadro; public float tiempo; public bool medido; public float factor = 1f; }
    readonly Dictionary<Renderer, Copia> copiasArma = new Dictionary<Renderer, Copia>();

    // Esconder las copias de armas que ya no se estan usando (cambio de arma)
    void LimpiarCopias()
    {
        foreach (var kv in copiasArma)
            if (kv.Value.go != null && Time.time - kv.Value.tiempo > 0.25f && kv.Value.go.activeSelf) kv.Value.go.SetActive(false);
    }
    readonly Dictionary<SkinnedMeshRenderer, Mesh> horneadas = new Dictionary<SkinnedMeshRenderer, Mesh>();
    void DibujarArma(BrazosProtagonista bp)
    {
        Unity.FPS.Game.WeaponController arma = bp.GetComponentInParent<Unity.FPS.Game.WeaponController>();
        if (!avisoArma)
        {
            avisoArma = true;
            int n = 0;
            if (arma != null) foreach (Renderer r in arma.GetComponentsInChildren<Renderer>()) if (r.enabled && !bp.EsBrazo(r)) n++;
            Debug.Log("[COD2] Cuerpo: arma=" + (arma != null ? arma.name : "NINGUNA") + " piezas=" + n + " ojoModelo=" + (bp.NodoCamara != null ? bp.NodoCamara.name : "no"));
        }
        if (arma == null) return;
        foreach (Renderer r in arma.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || bp.EsBrazo(r)) continue;
            string nr = r.name.ToLower();
            if (nr.Contains("cross") || nr.Contains("enemy")) continue;   // mira y otras ayudas del modelo
            Matrix4x4 m4;
            Mesh malla;
            if (r is MeshRenderer mr)
            {
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                malla = mf.sharedMesh;
                m4 = corrArma * mapa * mr.localToWorldMatrix;
            }
            else if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
            {
                if (!horneadas.TryGetValue(smr, out Mesh m) || m == null) { m = new Mesh(); horneadas[smr] = m; }
                smr.BakeMesh(m, false);
                malla = m;
                m4 = corrArma * mapa * Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
            }
            else continue;
            if (!copiasArma.TryGetValue(r, out Copia c) || c.go == null)
            {
                c = new Copia { go = new GameObject("ArmaTerceraPersona_" + r.name) };
                c.go.layer = CapaCompleto;
                c.go.transform.SetParent(transform, false);
                c.mf = c.go.AddComponent<MeshFilter>();
                c.mr = c.go.AddComponent<MeshRenderer>();
                c.mr.sharedMaterials = r.sharedMaterials;
                c.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                copiasArma[r] = c;
            }
            c.mf.sharedMesh = malla;
            c.go.transform.SetPositionAndRotation(m4.GetPosition(), m4.rotation);
            Vector3 esc = m4.lossyScale;
            Vector3 padre = transform.lossyScale;
            c.go.transform.localScale = new Vector3(esc.x / padre.x, esc.y / padre.y, esc.z / padre.z);
            c.cuadro = Time.frameCount;
            c.tiempo = Time.time;
            c.go.SetActive(!completoOculto);
        }
    }

    void Dibujar(Mesh m, Matrix4x4 mat, Material[] mats)
    {
        for (int i = 0; i < m.subMeshCount && i < mats.Length; i++)
            if (mats[i] != null) Graphics.DrawMesh(m, mat, mats[i], CapaCompleto, null, i, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
    }

    // Cuanto se adelanta el arma (y las manos) desde los ojos, para que los brazos no se metan en el cuerpo
    public static float AdelanteArma = 0.2f;

    static float LargoBrazo(Animator a)
    {
        Transform b = a.GetBoneTransform(HumanBodyBones.RightUpperArm), c = a.GetBoneTransform(HumanBodyBones.RightLowerArm), m = a.GetBoneTransform(HumanBodyBones.RightHand);
        if (b == null || c == null || m == null) return 0f;
        return Vector3.Distance(b.position, c.position) + Vector3.Distance(c.position, m.position);
    }

    readonly Vector3[] objPos = new Vector3[2];
    readonly Quaternion[] objRot = new Quaternion[2];
    readonly bool[] tieneObj = new bool[2];
    readonly Dictionary<Transform, Quaternion> dedoUltimo = new Dictionary<Transform, Quaternion>();
    float ultimoValido = -10f;
    readonly Dictionary<Transform, Quaternion> manoReposo = new Dictionary<Transform, Quaternion>();
    readonly Dictionary<Transform, Quaternion> dedoReposo = new Dictionary<Transform, Quaternion>();
    Matrix4x4 mapa = Matrix4x4.identity;
    Matrix4x4 corrArma = Matrix4x4.identity;
    float brazosAnim, pesoCaminataCine;
    Transform[] huesosBrazos;
    Quaternion[] rotBrazosAnim;

    void GuardarBrazosAnim()
    {
        if (huesosBrazos == null)
        {
            List<Transform> l = new List<Transform>();
            foreach (HumanBodyBones hb in new[] { HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm,
                HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
            { Transform t = Animador.GetBoneTransform(hb); if (t != null) l.Add(t); }
            for (int i = (int)HumanBodyBones.LeftThumbProximal; i <= (int)HumanBodyBones.RightLittleDistal; i++)
            { Transform t = Animador.GetBoneTransform((HumanBodyBones)i); if (t != null) l.Add(t); }
            huesosBrazos = l.ToArray();
            rotBrazosAnim = new Quaternion[huesosBrazos.Length];
        }
        for (int i = 0; i < huesosBrazos.Length; i++) rotBrazosAnim[i] = huesosBrazos[i].localRotation;
    }

    void MezclarBrazosAnim(float w)
    {
        if (huesosBrazos == null) return;
        for (int i = 0; i < huesosBrazos.Length; i++)
            huesosBrazos[i].localRotation = Quaternion.Slerp(huesosBrazos[i].localRotation, rotBrazosAnim[i], w);
    }
    Quaternion giroMapa = Quaternion.identity;

    void BrazoAlArma(Animator fuente, bool izq)
    {
        Transform hombro = Animador.GetBoneTransform(izq ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
        Transform codoT = Animador.GetBoneTransform(izq ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
        Transform mano = Animador.GetBoneTransform(izq ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        Transform manoF = fuente != null ? fuente.GetBoneTransform(izq ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand) : null;
        if (hombro == null || codoT == null || mano == null) return;

        // Objetivo de la mano guardado respecto al jugador y suavizado: al cambiar de arma (o si un
        // cuadro no hay arma) la mano no salta ni tiembla, se desliza a la nueva posicion
        int lado = izq ? 0 : 1;
        if (manoF != null)
        {
            Vector3 tl = transform.InverseTransformPoint(mapa.MultiplyPoint3x4(manoF.position));
            Quaternion rl = Quaternion.Inverse(transform.rotation) * (giroMapa * manoF.rotation);
            float kk = 1f - Mathf.Exp(-45f * Mathf.Max(Time.deltaTime, 1e-4f));   // casi pegado: el arma y las manos se mueven juntas
            if (!tieneObj[lado] || Time.time < AcomodarHasta) { objPos[lado] = tl; objRot[lado] = rl; tieneObj[lado] = true; }
            objPos[lado] = Vector3.Lerp(objPos[lado], tl, kk);
            objRot[lado] = Quaternion.Slerp(objRot[lado], rl, kk);
        }
        else if (!tieneObj[lado]) return;

        float l1 = Vector3.Distance(hombro.position, codoT.position);
        float l2 = Vector3.Distance(codoT.position, mano.position);
        Vector3 S = hombro.position;
        Vector3 T = transform.TransformPoint(objPos[lado]);
        Vector3 dir = T - S;
        float d = dir.magnitude;
        if (d < 1e-4f) return;
        dir /= d;
        d = Mathf.Clamp(d, Mathf.Abs(l1 - l2) + 0.001f, (l1 + l2) * 0.999f);
        float a = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));
        // Codo hacia abajo y un poco hacia afuera
        Vector3 afuera = transform.right * (izq ? -1f : 1f);
        Vector3 pista = Vector3.ProjectOnPlane(Vector3.down * 0.6f + afuera * 0.9f - transform.forward * 0.1f, dir);
        if (pista.sqrMagnitude < 1e-6f) pista = Vector3.ProjectOnPlane(Vector3.down, dir);
        Vector3 codo = S + dir * a + pista.normalized * h;
        Vector3 manoFinal = S + dir * d;

        hombro.rotation = Quaternion.FromToRotation(codoT.position - S, codo - S) * hombro.rotation;
        codoT.rotation = Quaternion.FromToRotation(mano.position - codoT.position, manoFinal - codo) * codoT.rotation;
        // Giro de la mano repartido con el antebrazo (si no, la muñeca se retuerce y la piel cuelga)
        if (!manoReposo.TryGetValue(mano, out Quaternion repM)) { repM = mano.localRotation; manoReposo[mano] = repM; }
        Quaternion manoMundo = transform.rotation * objRot[lado];
        mano.rotation = manoMundo;
        Quaternion delta = mano.localRotation * Quaternion.Inverse(repM);
        if (delta.w < 0f) delta = new Quaternion(-delta.x, -delta.y, -delta.z, -delta.w);
        Vector3 ejeM = mano.localPosition.normalized;
        Vector3 proj = Vector3.Project(new Vector3(delta.x, delta.y, delta.z), ejeM);
        float mag = Mathf.Sqrt(proj.sqrMagnitude + delta.w * delta.w);
        if (mag > 1e-5f && ejeM.sqrMagnitude > 0.5f)
        {
            Quaternion giro = new Quaternion(proj.x / mag, proj.y / mag, proj.z / mag, delta.w / mag);
            codoT.rotation = codoT.rotation * Quaternion.Slerp(Quaternion.identity, giro, 0.85f);
            mano.rotation = manoMundo;
        }
        // Y que la muñeca no se doble mas de 55 grados respecto al antebrazo
        mano.localRotation = Quaternion.RotateTowards(repM, mano.localRotation, 55f);

        // Dedos: mismo giro local que los de primera persona (mismo esqueleto)
        int ini = izq ? (int)HumanBodyBones.LeftThumbProximal : (int)HumanBodyBones.RightThumbProximal;
        for (int i = ini; i < ini + 15; i++)
        {
            Transform dC = Animador.GetBoneTransform((HumanBodyBones)i);
            if (dC == null) continue;
            Transform dF = fuente != null ? fuente.GetBoneTransform((HumanBodyBones)i) : null;
            if (dF == null)
            {
                // Sin arma este cuadro: dedos como estaban
                if (dedoUltimo.TryGetValue(dC, out Quaternion ult)) dC.localRotation = ult;
                continue;
            }
            if (!dedoReposo.TryGetValue(dC, out Quaternion rep)) { rep = dC.localRotation; dedoReposo[dC] = rep; }
            // El rig de Mixamo deforma los dedos (sobre todo el pulgar) si se doblan mucho: limitar el giro
            bool pulgar = (i - ini) < 3;
            // Modelo nuevo con dedos bien rigueados: se cierran para agarrar el arma, con un limite por si acaso
            bool menique = false;   // anular y meñique   // el meñique arrastra la manilla de la muñeca: casi quieto
            Quaternion obj = Quaternion.Slerp(rep, dF.localRotation, pulgar ? 0.5f : 0.7f);
            dC.localRotation = Quaternion.RotateTowards(rep, obj, pulgar ? 35f : (menique ? 20f : 60f));
            dedoUltimo[dC] = dC.localRotation;
        }
    }

    void QuitarCapaDeCamaras()
    {
        if (completo) return;
        foreach (Camera c in FindObjectsByType<Camera>())
            if (!CamarasConCuerpo.Contains(c)) c.cullingMask &= ~(1 << CapaCompleto);
    }

    // Para cinematicas: mostrar el modelo entero (con cabeza y brazos) o volver al modo primera persona
    public void MostrarCompleto(bool si)
    {
        completo = si;
        for (int i = 0; i < visibles.Count; i++)
        {
            visibles[i].sharedMesh = si ? mallasCompletas[i] : mallasCuerpo[i];
            visibles[i].shadowCastingMode = si ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            sombras[i].enabled = !si;
            visibles[i].enabled = false;
            if (i < enteros.Count) { enteros[i].gameObject.layer = si ? 0 : CapaCompleto; enteros[i].shadowCastingMode = si ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off; }
        }
        if (!si) QuitarCapaDeCamaras();
    }

    // Pausar las animaciones de caminar (por ejemplo si una cinematica quiere animar el cuerpo a su manera)
    public void AnimacionPropia(bool si)
    {
        if (grafo.IsValid()) { if (si) grafo.Stop(); else grafo.Play(); }
    }

    void OnDestroy()
    {
        if (grafo.IsValid()) grafo.Destroy();
        if (Instancia == this) Instancia = null;
    }

    // ---------------------------------------------------------------
    // Quitar la manilla de colores de las muñecas: se detecta por el color de la textura
    // (amarillo/azul/rojo muy fuertes cerca de la muñeca). Esos puntos se pintan como la piel
    // o el guante de al lado y se pegan del todo a la mano (asi no se estiran con los dedos).
    // ---------------------------------------------------------------
    static readonly Dictionary<Mesh, Mesh> sinManilla = new Dictionary<Mesh, Mesh>();

    public static Mesh QuitarManilla(SkinnedMeshRenderer smr, Animator a)
    {
        Mesh m = smr.sharedMesh;
        if (m == null || a == null || !m.isReadable) return m;
        if (sinManilla.TryGetValue(m, out Mesh hecha) && hecha != null) return hecha;
        Material mat = smr.sharedMaterial;
        Texture tex = mat == null ? null : (mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null) ?? mat.mainTexture;
        if (tex == null) return m;

        // Leer la textura (aunque no tenga Read/Write) pasandola por la tarjeta de video
        const int lado = 1024;
        RenderTexture rt = RenderTexture.GetTemporary(lado, lado, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(tex, rt);
        RenderTexture antes = RenderTexture.active;
        RenderTexture.active = rt;
        Texture2D t2 = new Texture2D(lado, lado, TextureFormat.RGBA32, false);
        t2.ReadPixels(new Rect(0, 0, lado, lado), 0, 0);
        t2.Apply();
        RenderTexture.active = antes;
        RenderTexture.ReleaseTemporary(rt);

        Vector3[] v = m.vertices;
        Vector2[] uv = m.uv;
        BoneWeight[] bw = m.boneWeights;
        Matrix4x4[] bind = m.bindposes;
        Transform[] huesos = smr.bones;
        if (uv == null || uv.Length != v.Length || bw.Length != v.Length) { Destroy(t2); return m; }

        bool[] esBanda = new bool[v.Length];
        int cuantos = 0;
        List<int> cerca = new List<int>();
        int[] idxManos = new int[2];
        foreach (bool izq in new[] { true, false })
        {
            Transform mano = a.GetBoneTransform(izq ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            Transform ante = a.GetBoneTransform(izq ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            int iM = System.Array.IndexOf(huesos, mano), iA = System.Array.IndexOf(huesos, ante);
            idxManos[izq ? 0 : 1] = iM;
            if (iM < 0 || iA < 0) continue;
            // Posiciones de la muñeca y el codo en el espacio de la malla (pose de rigging)
            Vector3 pM = bind[iM].inverse.GetColumn(3), pA = bind[iA].inverse.GetColumn(3);
            float radio = Vector3.Distance(pM, pA) * 0.45f;
            for (int i = 0; i < v.Length; i++)
            {
                if ((v[i] - pM).sqrMagnitude > radio * radio) continue;
                cerca.Add(i);
                Color c = t2.GetPixelBilinear(uv[i].x, uv[i].y);
                Color.RGBToHSV(c, out float h, out float s, out float val);
                bool amarillo = h > 0.1f && h < 0.2f, rojo = h < 0.03f || h > 0.94f, azul = h > 0.55f && h < 0.72f;
                if (s > 0.55f && val > 0.25f && (amarillo || rojo || azul))
                {
                    esBanda[i] = true; cuantos++;
                    // Pegado del todo a la mano
                    bw[i] = new BoneWeight { boneIndex0 = iM, weight0 = 1f };
                }
            }
        }
        if (cuantos == 0) { Destroy(t2); sinManilla[m] = m; return m; }

        // Pintar cada punto de la manilla con el color del vecino mas cercano que no sea manilla
        for (int k = 0; k < cerca.Count; k++)
        {
            int i = cerca[k];
            if (!esBanda[i]) continue;
            float mejor = float.MaxValue; int elegido = -1;
            for (int q = 0; q < cerca.Count; q++)
            {
                int j = cerca[q];
                if (esBanda[j]) continue;
                float d = (v[j] - v[i]).sqrMagnitude;
                if (d < mejor) { mejor = d; elegido = j; }
            }
            if (elegido >= 0) uv[i] = uv[elegido];
        }
        Destroy(t2);

        Mesh nueva = Instantiate(m);
        nueva.name = m.name + "_SinManilla";
        nueva.uv = uv;
        nueva.boneWeights = bw;
        sinManilla[m] = nueva;
        Debug.Log("[COD2] Manilla quitada: " + cuantos + " puntos");
        return nueva;
    }

    // ---------------------------------------------------------------
    // Recorta una malla con piel: quedarse=true deja solo lo de esos huesos, false lo quita
    // ---------------------------------------------------------------
    public static Mesh RecortarMalla(SkinnedMeshRenderer smr, HashSet<Transform> huesosSel, bool quedarse, string sufijo)
    {
        Mesh m = smr.sharedMesh;
        if (m == null) return null;
        if (!m.isReadable) { Debug.LogWarning("[COD2] La malla " + m.name + " no tiene Read/Write: corran Herramientas > Preparar protagonista"); return m; }
        Transform[] huesos = smr.bones;
        bool[] sel = new bool[huesos.Length];
        for (int i = 0; i < huesos.Length; i++) sel[i] = huesos[i] != null && huesosSel.Contains(huesos[i]);
        BoneWeight[] pesos = m.boneWeights;
        if (pesos == null || pesos.Length == 0) return m;
        bool[] vale = new bool[pesos.Length];
        for (int v = 0; v < pesos.Length; v++)
        {
            BoneWeight w = pesos[v];
            float p = 0f;
            if (w.boneIndex0 < sel.Length && sel[w.boneIndex0]) p += w.weight0;
            if (w.boneIndex1 < sel.Length && sel[w.boneIndex1]) p += w.weight1;
            if (w.boneIndex2 < sel.Length && sel[w.boneIndex2]) p += w.weight2;
            if (w.boneIndex3 < sel.Length && sel[w.boneIndex3]) p += w.weight3;
            vale[v] = quedarse ? p > 0.5f : p < 0.35f;
        }
        Mesh nueva = Instantiate(m);
        nueva.name = m.name + sufijo;
        for (int sub = 0; sub < m.subMeshCount; sub++)
        {
            int[] tri = m.GetTriangles(sub);
            List<int> quedan = new List<int>(tri.Length);
            for (int i = 0; i + 2 < tri.Length; i += 3)
                if (vale[tri[i]] && vale[tri[i + 1]] && vale[tri[i + 2]]) { quedan.Add(tri[i]); quedan.Add(tri[i + 1]); quedan.Add(tri[i + 2]); }
            nueva.SetTriangles(quedan, sub);
        }
        return nueva;
    }
}

