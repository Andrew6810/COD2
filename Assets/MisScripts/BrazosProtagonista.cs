using System.Collections.Generic;
using UnityEngine;

// BRAZOS DEL PROTAGONISTA en primera persona.
// Pone los brazos del modelo del protagonista (Assets/Protagonista) encima de los
// brazos que vienen con cada arma, y en cada cuadro les copia el movimiento
// (hombro, brazo, antebrazo, mano y dedos). Asi se conservan TODAS las
// animaciones de las armas (sacar, disparar, recargar...) pero se ven los brazos nuevos.
// Del modelo completo solo se dejan los brazos (el resto de la malla se recorta).
// Lo agrega solo BrazosAnimados si el GestorRondas tiene el modelo del protagonista.
[DefaultExecutionOrder(1000)]   // despues de la animacion del arma y de los brazos por codigo
public class BrazosProtagonista : MonoBehaviour
{
    public static GameObject Modelo;   // lo pone el GestorRondas
    public static BrazosProtagonista Activo;   // el que se esta viendo ahora (lo usa CuerpoProtagonista)
    public int UltimoCuadro { get; private set; }
    public int VistoCuadro { get; private set; }
    public Animator AnimP { get; private set; }
    public Transform NodoCamara { get; private set; }   // el "ojo" del modelo de brazos
    const string NombreHijo = "BrazosDelProtagonista";

    class Cadena
    {
        public Transform[] fp;     // huesos de los brazos del arma
        public Transform[] prota;  // huesos equivalentes del protagonista
        public Quaternion[] reposo;
        public bool pulgar, menique;
    }

    class Lado
    {
        public Transform fpBrazo, fpAntebrazo, fpMano;
        public Transform pBrazo, pAntebrazo, pMano;
        public Transform fpIndice, fpMedio, fpAnular, pIndice, pMedio, pAnular;
        public List<Cadena> dedos = new List<Cadena>();
        public Quaternion manoReposo, brazoReposo, antebrazoReposo;
        public bool listo;
    }

    Transform modelo;
    Lado izq, der;
    readonly List<Renderer> originales = new List<Renderer>();
    readonly List<Renderer> nuevos = new List<Renderer>();
    bool preparado;

    void Start()
    {
        Preparar();
    }

    // Lo llama BrazosProcedurales en su copia de los brazos
    public void Reactivar()
    {
        enabled = true;
        if (!preparado) Preparar();
        Mostrar(true);
    }

    void Preparar()
    {
        if (preparado) return;
        if (Modelo == null) { enabled = false; return; }

        // Si ya existe (por ejemplo en una copia de estos brazos), reutilizarlo
        Transform ya = transform.Find(NombreHijo);
        if (ya != null) modelo = ya;
        else
        {
            GameObject g = Instantiate(Modelo);
            g.name = NombreHijo;
            modelo = g.transform;
            foreach (MonoBehaviour mb in g.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
            foreach (Collider c in g.GetComponentsInChildren<Collider>(true)) Destroy(c);
        }

        Animator anim = modelo.GetComponentInChildren<Animator>(true);
        if (anim == null || !anim.isHuman) { Debug.LogWarning("[COD2] El protagonista no es humanoide: dale Herramientas > Preparar protagonista"); Destroy(modelo.gameObject); enabled = false; return; }
        anim.enabled = false;   // los huesos los movemos nosotros
        AnimP = anim;
        foreach (Camera c in GetComponentsInChildren<Camera>(true)) if (modelo == null || !c.transform.IsChildOf(modelo)) { NodoCamara = c.transform; break; }
        if (NodoCamara == null) NodoCamara = Buscar("camera");

        izq = ArmarLado(anim, "l", true);
        der = ArmarLado(anim, "r", false);
        if (izq == null || der == null) { Debug.LogWarning("[COD2] No encontre los huesos de los brazos del arma o del protagonista."); Destroy(modelo.gameObject); enabled = false; return; }

        // Escala: que los brazos del protagonista midan lo mismo que los del arma
        if (ya == null)
        {
            float largoFp = Largo(izq.fpBrazo, izq.fpAntebrazo, izq.fpMano) + Largo(der.fpBrazo, der.fpAntebrazo, der.fpMano);
            float largoP = Largo(izq.pBrazo, izq.pAntebrazo, izq.pMano) + Largo(der.pBrazo, der.pAntebrazo, der.pMano);
            if (largoP > 0.0001f) modelo.localScale *= largoFp / largoP;
            // Ponerlo de una vez con los hombros donde estan los del arma
            Vector3 medioFp = (izq.fpBrazo.position + der.fpBrazo.position) * 0.5f;
            Vector3 medioP = (izq.pBrazo.position + der.pBrazo.position) * 0.5f;
            modelo.position += medioFp - medioP;
            modelo.SetParent(transform, true);
        }

        // Dejar solo los brazos y las manos
        int capa = izq.fpMano.gameObject.layer;
        foreach (Transform t in modelo.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = capa;
        nuevos.Clear();
        foreach (SkinnedMeshRenderer smr in modelo.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (ya == null) RecortarBrazos(smr, anim);
            smr.updateWhenOffscreen = true;
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            smr.receiveShadows = false;
            nuevos.Add(smr);
        }
        foreach (MeshRenderer mr in modelo.GetComponentsInChildren<MeshRenderer>(true)) mr.enabled = false;   // sombrero u objetos sueltos

        // Esconder los brazos viejos (solo la malla de los brazos, el arma se sigue viendo)
        originales.Clear();
        foreach (SkinnedMeshRenderer smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr.transform.IsChildOf(modelo)) continue;
            // Solo la malla de los brazos ("armsModel"); el arma tambien tiene los huesos en su lista pero no se esconde
            string n = smr.name.ToLower();
            if (n.Contains("arm") && !n.Contains("wpn")) originales.Add(smr);
        }
        // Que el arma no use los huesos de los brazos: si una malla tiene brazos y arma juntos, se deja
        preparado = true;
        Mostrar(true);
    }

    // Para que el cuerpo completo copie el arma sin copiar los brazos
    public bool EsBrazo(Renderer r)
    {
        if (r == null) return true;
        if (originales.Contains(r)) return true;
        return modelo != null && r.transform.IsChildOf(modelo);
    }

    void Mostrar(bool nuevosVisibles)
    {
        foreach (Renderer r in originales) if (r != null) r.enabled = !nuevosVisibles;
        foreach (Renderer r in nuevos) if (r != null) r.enabled = nuevosVisibles;
    }

    void OnDisable()
    {
        // Si se apaga, volver a mostrar los brazos del arma
        foreach (Renderer r in originales) if (r != null) r.enabled = true;
    }

    void OnEnable()
    {
        if (preparado) Mostrar(true);
    }

    // ---------------------------------------------------------------

    Lado ArmarLado(Animator a, string l, bool izquierdo)
    {
        Lado s = new Lado
        {
            fpBrazo = Buscar(l + "_upperarm"),
            fpAntebrazo = Buscar(l + "_forearm"),
            fpMano = Buscar(l + "_hand"),
            pBrazo = a.GetBoneTransform(izquierdo ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm),
            pAntebrazo = a.GetBoneTransform(izquierdo ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm),
            pMano = a.GetBoneTransform(izquierdo ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand),
        };
        if (s.fpBrazo == null || s.fpAntebrazo == null || s.fpMano == null || s.pBrazo == null || s.pAntebrazo == null || s.pMano == null) return null;

        // Dedos: brazos del arma (bip01_X_fingerN, el pulgar es X_finger0) -> protagonista
        string b = "bip01_" + l + "_finger";
        AgregarDedo(s, new[] { Buscar(l + "_finger0"), Buscar(l + "_finger01"), Buscar(l + "_finger02"), Buscar(l + "_finger02_end") }, a, izquierdo, 0);
        AgregarDedo(s, new[] { Buscar(b + "1"), Buscar(b + "11"), Buscar(b + "12"), Buscar(b + "12_end") }, a, izquierdo, 1);
        AgregarDedo(s, new[] { Buscar(b + "2"), Buscar(b + "21"), Buscar(b + "22"), Buscar(b + "22_end") }, a, izquierdo, 2);
        AgregarDedo(s, new[] { Buscar(b + "3"), Buscar(b + "31"), Buscar(b + "32"), Buscar(b + "32_end") }, a, izquierdo, 3);
        AgregarDedo(s, new[] { Buscar(b + "4"), Buscar(b + "41"), Buscar(b + "42"), Buscar(b + "42_end") }, a, izquierdo, 4);

        s.fpIndice = Buscar(b + "1"); s.fpMedio = Buscar(b + "2"); s.fpAnular = Buscar(b + "3");
        s.pIndice = a.GetBoneTransform(izquierdo ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
        s.pMedio = a.GetBoneTransform(izquierdo ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
        s.pAnular = a.GetBoneTransform(izquierdo ? HumanBodyBones.LeftRingProximal : HumanBodyBones.RightRingProximal);
        if (s.pAnular == null) s.pAnular = a.GetBoneTransform(izquierdo ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
        s.manoReposo = s.pMano.localRotation;
        s.brazoReposo = s.pBrazo.localRotation;
        s.antebrazoReposo = s.pAntebrazo.localRotation;
        s.listo = true;
        return s;
    }

    void AgregarDedo(Lado s, Transform[] fp, Animator a, bool izq, int dedo)
    {
        HumanBodyBones[] hb;
        switch (dedo)
        {
            case 0: hb = izq ? new[] { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal } : new[] { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal }; break;
            case 1: hb = izq ? new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal } : new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal }; break;
            case 2: hb = izq ? new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal } : new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal }; break;
            case 3: hb = izq ? new[] { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal } : new[] { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal }; break;
            default: hb = izq ? new[] { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal } : new[] { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal }; break;
        }
        List<Transform> p = new List<Transform>();
        foreach (HumanBodyBones h in hb)
        {
            Transform t = a.GetBoneTransform(h);
            if (t == null) break;
            p.Add(t);
        }
        if (p.Count == 0) return;
        // La punta del dedo del protagonista (hijo del ultimo hueso, si tiene)
        Transform ultimo = p[p.Count - 1];
        if (ultimo.childCount > 0) p.Add(ultimo.GetChild(0));

        List<Transform> f = new List<Transform>();
        foreach (Transform t in fp) { if (t == null) break; f.Add(t); }
        int n = Mathf.Min(f.Count, p.Count);
        if (n < 2) return;
        Transform[] pr = p.GetRange(0, n).ToArray();
        Quaternion[] rep = new Quaternion[n];
        for (int i = 0; i < n; i++) rep[i] = pr[i].localRotation;
        s.dedos.Add(new Cadena { fp = f.GetRange(0, n).ToArray(), prota = pr, reposo = rep, pulgar = dedo == 0, menique = false });   // (el modelo sin manilla ya no necesita frenar anular y meñique)
    }

    Transform Buscar(string nombre)
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t.name == nombre && (modelo == null || !t.IsChildOf(modelo))) return t;
        return null;
    }

    static float Largo(Transform a, Transform b, Transform c) => Vector3.Distance(a.position, b.position) + Vector3.Distance(b.position, c.position);

    // ---------------------------------------------------------------
    // Copiar el movimiento cada cuadro
    // ---------------------------------------------------------------

    void LateUpdate()
    {
        if (!preparado || modelo == null) return;
        if (nuevos.Count > 0 && nuevos[0] != null && !nuevos[0].enabled) Mostrar(true);
        Copiar(izq);
        Copiar(der);
        bool visible = false;
        foreach (Renderer r in nuevos) if (r != null && r.enabled && r.gameObject.activeInHierarchy) { visible = true; break; }
        if (visible)
        {
            // No cambiar de "brazos activos" mientras los anteriores se sigan viendo (al cambiar de arma
            // se ven las dos un momento y si no, el cuerpo saltaria entre una y otra cada cuadro)
            VistoCuadro = Time.frameCount;
            if (Activo == null || Activo == this || !Activo.isActiveAndEnabled || Activo.VistoCuadro < Time.frameCount - 1) Activo = this;
            if (Activo == this) UltimoCuadro = Time.frameCount;
        }
    }

    static void Copiar(Lado s)
    {
        if (s == null || !s.listo) return;

        // Volver a la pose de reposo cada cuadro: como estos huesos no los mueve ningun Animator,
        // si no se reinician los giros se van acumulando y el brazo tiembla (sobre todo al cambiar de arma)
        s.pBrazo.localRotation = s.brazoReposo;
        s.pAntebrazo.localRotation = s.antebrazoReposo;
        s.pMano.localRotation = s.manoReposo;
        foreach (Cadena c in s.dedos)
            for (int i = 0; i < c.prota.Length; i++) if (c.reposo != null && i < c.reposo.Length) c.prota[i].localRotation = c.reposo[i];

        // IK de dos huesos con el largo REAL del brazo del protagonista (sin estirar la malla):
        // la mano llega exacto a la del arma y el codo apunta hacia donde esta el codo del arma.
        float l1 = Vector3.Distance(s.pBrazo.position, s.pAntebrazo.position);
        float l2 = Vector3.Distance(s.pAntebrazo.position, s.pMano.position);
        Vector3 objetivo = s.fpMano.position;
        Vector3 hombro = s.fpBrazo.position;
        Vector3 dir = objetivo - hombro;
        float d = dir.magnitude;
        if (d < 1e-5f) return;
        dir /= d;
        float alcance = (l1 + l2) * 0.995f;
        float minimo = Mathf.Abs(l1 - l2) * 1.05f + 0.001f;
        // Si no alcanza (o queda muy encogido), se corre el hombro: queda detras de la camara y no se ve
        if (d > alcance) { hombro = objetivo - dir * alcance; d = alcance; }
        else if (d < minimo) { hombro = objetivo - dir * minimo; d = minimo; }
        float a = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));
        Vector3 haciaCodo = Vector3.ProjectOnPlane(s.fpAntebrazo.position - hombro, dir);
        if (haciaCodo.sqrMagnitude < 1e-8f) haciaCodo = Vector3.ProjectOnPlane(Vector3.down, dir);
        haciaCodo.Normalize();
        Vector3 codo = hombro + dir * a + haciaCodo * h;

        s.pBrazo.position = hombro;
        Alinear(s.pBrazo, s.pAntebrazo.position, hombro, codo);
        Alinear(s.pAntebrazo, s.pMano.position, codo, objetivo);

        // Mano: mismo giro (usando hacia donde van los dedos y el lado del pulgar)
        if (s.pMedio != null && s.fpMedio != null && s.pIndice != null && s.fpIndice != null && s.pAnular != null && s.fpAnular != null)
        {
            Quaternion fp = Marco(s.fpMano.position, s.fpMedio.position, s.fpIndice.position, s.fpAnular.position);
            Quaternion p = Marco(s.pMano.position, s.pMedio.position, s.pIndice.position, s.pAnular.position);
            s.pMano.rotation = fp * Quaternion.Inverse(p) * s.pMano.rotation;
        }
        // Repartir el giro de la mano con el antebrazo (si no, la muñeca se tuerce como un dulce envuelto)
        Quaternion manoMundo = s.pMano.rotation;
        Quaternion delta = s.pMano.localRotation * Quaternion.Inverse(s.manoReposo);
        if (delta.w < 0f) delta = new Quaternion(-delta.x, -delta.y, -delta.z, -delta.w);
        Vector3 eje = s.pMano.localPosition.normalized;
        Vector3 proj = Vector3.Project(new Vector3(delta.x, delta.y, delta.z), eje);
        float mag = Mathf.Sqrt(proj.sqrMagnitude + delta.w * delta.w);
        if (mag > 1e-5f && eje.sqrMagnitude > 0.5f)
        {
            Quaternion giro = new Quaternion(proj.x / mag, proj.y / mag, proj.z / mag, delta.w / mag);
            s.pAntebrazo.rotation = s.pAntebrazo.rotation * Quaternion.Slerp(Quaternion.identity, giro, 0.8f);
            s.pMano.rotation = manoMundo;
        }
        // Y la mano exactamente donde esta la del arma (para que agarre bien)
        s.pMano.position = s.fpMano.position;

        // Dedos
        foreach (Cadena c in s.dedos)
            for (int i = 0; i < c.prota.Length - 1; i++)
            {
                Alinear(c.prota[i], c.prota[i + 1].position, c.fp[i].position, c.fp[i + 1].position);
                // Que no se doblen mas de la cuenta (el rig de Mixamo deforma el guante, sobre todo el pulgar)
                c.prota[i].localRotation = Quaternion.RotateTowards(c.reposo[i], c.prota[i].localRotation, c.pulgar ? 35f : (c.menique ? 20f : 75f));
            }
    }

    static void Alinear(Transform hueso, Vector3 hijoActual, Vector3 desdeFp, Vector3 hastaFp)
    {
        Vector3 actual = hijoActual - hueso.position;
        Vector3 deseado = hastaFp - desdeFp;
        if (actual.sqrMagnitude < 1e-8f || deseado.sqrMagnitude < 1e-8f) return;
        hueso.rotation = Quaternion.FromToRotation(actual, deseado) * hueso.rotation;
    }

    static Quaternion Marco(Vector3 mano, Vector3 medio, Vector3 indice, Vector3 anular)
    {
        Vector3 adelante = (medio - mano).normalized;
        Vector3 lado = Vector3.ProjectOnPlane(indice - anular, adelante).normalized;
        if (lado.sqrMagnitude < 1e-6f) lado = Vector3.up;
        return Quaternion.LookRotation(adelante, lado);
    }

    // ---------------------------------------------------------------
    // Dejar solo los triangulos de los brazos y las manos
    // ---------------------------------------------------------------

    static void RecortarBrazos(SkinnedMeshRenderer smr, Animator a)
    {
        Mesh m = smr.sharedMesh;
        if (m == null) return;
        HashSet<Transform> brazos = new HashSet<Transform>();
        foreach (HumanBodyBones hb in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm })
        {
            Transform t = a.GetBoneTransform(hb);
            if (t == null) continue;
            foreach (Transform x in t.GetComponentsInChildren<Transform>(true)) brazos.Add(x);
        }
        Transform[] huesos = smr.bones;
        bool[] esBrazo = new bool[huesos.Length];
        for (int i = 0; i < huesos.Length; i++) esBrazo[i] = huesos[i] != null && brazos.Contains(huesos[i]);

        if (!m.isReadable)
        {
            Debug.LogWarning("[COD2] El modelo del protagonista no tiene Read/Write activado. Corran Herramientas > Preparar protagonista.");
            return;
        }
        BoneWeight[] pesos = m.boneWeights;
        if (pesos == null || pesos.Length == 0) return;
        bool[] vale = new bool[pesos.Length];
        for (int v = 0; v < pesos.Length; v++)
        {
            BoneWeight w = pesos[v];
            float enBrazo = 0f;
            if (w.boneIndex0 < esBrazo.Length && esBrazo[w.boneIndex0]) enBrazo += w.weight0;
            if (w.boneIndex1 < esBrazo.Length && esBrazo[w.boneIndex1]) enBrazo += w.weight1;
            if (w.boneIndex2 < esBrazo.Length && esBrazo[w.boneIndex2]) enBrazo += w.weight2;
            if (w.boneIndex3 < esBrazo.Length && esBrazo[w.boneIndex3]) enBrazo += w.weight3;
            vale[v] = enBrazo > 0.5f;
        }

        Mesh nueva = Instantiate(m);
        nueva.name = m.name + "_SoloBrazos";
        for (int sub = 0; sub < m.subMeshCount; sub++)
        {
            int[] tri = m.GetTriangles(sub);
            List<int> quedan = new List<int>(tri.Length);
            for (int i = 0; i + 2 < tri.Length; i += 3)
                if (vale[tri[i]] && vale[tri[i + 1]] && vale[tri[i + 2]]) { quedan.Add(tri[i]); quedan.Add(tri[i + 1]); quedan.Add(tri[i + 2]); }
            nueva.SetTriangles(quedan, sub);
        }
        smr.sharedMesh = nueva;
    }
}
