using System.Collections.Generic;
using UnityEngine;
using Unity.FPS.Game;

// Hitbox pegada al modelo: una pieza por cada parte del cuerpo (cabeza, cuello,
// cadera, columna, pecho, brazos, antebrazos, manos, muslos, canillas y pies).
// Cada pieza se mide con la malla de verdad (los vertices que mueve ese hueso),
// va colgada del hueso y por eso sigue todas las animaciones.
// La pone ZonasDano en el jefe. Se ajusta en Herramientas > Hitbox del jefe.
public class HitboxModelo : MonoBehaviour
{
    public AjusteHitbox ajuste;
    public Animator animador;

    enum Parte { Cabeza, Torso, Brazos, Piernas }

    class Pieza
    {
        public Parte parte;
        public Transform hueso;
        public Collider col;
        public Damageable dano;
        public bool caja;
        public Vector3 tamBase;      // caja: tamano; capsula: (radio, alto, 0) — en unidades del hueso
        public Vector3 centroBase;
        public Transform ver;
        public Transform ancla;      // punto pegado al hueso (sin colision)
    }

    readonly List<Pieza> piezas = new List<Pieza>();
    readonly Dictionary<Transform, HumanBodyBones> huesosUsados = new Dictionary<Transform, HumanBodyBones>();
    bool muerto;
    float ultimoGrosor = -1f;
    bool viendo;

    // Que tipo de figura y de que hueso a que hueso (el segundo da la direccion)
    static readonly (HumanBodyBones hueso, HumanBodyBones hacia, Parte parte, bool caja)[] Plan =
    {
        (HumanBodyBones.Head, HumanBodyBones.LastBone, Parte.Cabeza, true),
        (HumanBodyBones.Neck, HumanBodyBones.Head, Parte.Torso, false),
        (HumanBodyBones.Hips, HumanBodyBones.Spine, Parte.Torso, true),
        (HumanBodyBones.Spine, HumanBodyBones.Chest, Parte.Torso, true),
        (HumanBodyBones.Chest, HumanBodyBones.UpperChest, Parte.Torso, true),
        (HumanBodyBones.UpperChest, HumanBodyBones.Neck, Parte.Torso, true),
        (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, Parte.Brazos, false),
        (HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, Parte.Brazos, false),
        (HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal, Parte.Brazos, true),
        (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, Parte.Brazos, false),
        (HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, Parte.Brazos, false),
        (HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal, Parte.Brazos, true),
        (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, Parte.Piernas, false),
        (HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, Parte.Piernas, false),
        (HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, Parte.Piernas, true),
        (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, Parte.Piernas, false),
        (HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, Parte.Piernas, false),
        (HumanBodyBones.RightFoot, HumanBodyBones.RightToes, Parte.Piernas, true),
    };

    void Start()
    {
        Armar();
        Health h = GetComponent<Health>();
        if (h != null) h.OnDie += () =>
        {
            muerto = true;
            foreach (Pieza pz in piezas) if (pz.col != null) pz.col.enabled = false;
            MostrarFiguras(false);
        };
    }

    // Borrar las piezas y volverlas a medir con la pose de ahora (lo mejor es en pose T)
    public void Rearmar()
    {
        foreach (Pieza pz in piezas)
        {
            if (pz.col != null) Destroy(pz.col.gameObject);
            if (pz.ancla != null) Destroy(pz.ancla.gameObject);
        }
        piezas.Clear();
        huesosUsados.Clear();
        viendo = false;
        Armar();
        if (ajuste != null && ajuste.mostrar) MostrarFiguras(true);
    }

    void Armar()
    {
        if (animador == null) animador = GetComponentInChildren<Animator>();
        if (animador == null || !animador.isHuman) { Debug.LogWarning("[COD2] HitboxModelo: el modelo no es humanoide"); return; }

        // Que huesos vamos a usar
        foreach (var p in Plan)
        {
            Transform t = animador.GetBoneTransform(p.hueso);
            if (t != null && !huesosUsados.ContainsKey(t)) huesosUsados[t] = p.hueso;
        }

        // Juntar los vertices de cada hueso (en la pose de ahora)
        Dictionary<Transform, List<Vector3>> vertices = new Dictionary<Transform, List<Vector3>>();
        foreach (Transform t in huesosUsados.Keys) vertices[t] = new List<Vector3>();
        foreach (SkinnedMeshRenderer smr in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            Mesh compartida = smr.sharedMesh;
            if (compartida == null || !smr.enabled) continue;
            BoneWeight[] pesos = compartida.boneWeights;
            if (pesos == null || pesos.Length == 0) continue;
            Transform[] huesos = smr.bones;
            // Cada hueso de la malla se asigna al hueso usado mas cercano hacia arriba (dedos -> mano, etc.)
            Transform[] destino = new Transform[huesos.Length];
            for (int i = 0; i < huesos.Length; i++)
            {
                Transform x = huesos[i];
                while (x != null && !huesosUsados.ContainsKey(x)) x = x.parent;
                destino[i] = x;
            }
            Vector3[] v = VerticesEnMundo(smr);
            int n = Mathf.Min(v.Length, pesos.Length);
            for (int i = 0; i < n; i++)
            {
                BoneWeight p = pesos[i];
                if (p.weight0 < 0.4f || p.boneIndex0 >= destino.Length) continue;
                Transform d = destino[p.boneIndex0];
                if (d == null) continue;
                vertices[d].Add(v[i]);
            }
        }

        // Crear una pieza por hueso
        Vector3 arribaJefe = transform.up, frenteJefe = transform.forward;
        foreach (var p in Plan)
        {
            Transform hueso = animador.GetBoneTransform(p.hueso);
            if (hueso == null || !vertices.TryGetValue(hueso, out List<Vector3> lista) || lista.Count < 12) continue;
            if (piezas.Exists(x => x.hueso == hueso)) continue;

            // Direccion de la pieza: hacia el siguiente hueso (o hacia arriba en la cabeza)
            Transform hacia = p.hacia != HumanBodyBones.LastBone ? animador.GetBoneTransform(p.hacia) : null;
            if (hacia == null && p.hueso == HumanBodyBones.Chest) hacia = animador.GetBoneTransform(HumanBodyBones.Neck);
            if (hacia == null && p.hueso == HumanBodyBones.Spine) hacia = animador.GetBoneTransform(HumanBodyBones.Neck);
            Vector3 eje = hacia != null ? (hacia.position - hueso.position) : arribaJefe;
            if (eje.sqrMagnitude < 0.0001f) eje = arribaJefe;
            eje.Normalize();
            Vector3 z = Vector3.ProjectOnPlane(frenteJefe, eje);
            if (z.sqrMagnitude < 0.001f) z = Vector3.ProjectOnPlane(arribaJefe, eje);
            Quaternion marco = Quaternion.LookRotation(z.normalized, eje);   // Y = a lo largo del hueso

            CrearPieza(p.parte, hueso, lista, marco, p.caja, hacia);
        }

        // La capsula grande del jefe ya no recibe balas (solo sirve para chocar)
        if (piezas.Count > 0)
        {
            foreach (Collider c in GetComponents<Collider>())
                if (!c.isTrigger && c.GetComponent<IgnoreHitDetection>() == null) { c.gameObject.AddComponent<IgnoreHitDetection>(); break; }
            ultimoGrosor = -1f;
            Aplicar();
        }
    }

    // Los vertices de la malla tal como se ven ahora, en el mundo.
    // Segun el modelo, "BakeMesh" a veces deja la malla sin la escala de los padres
    // (por eso la hitbox salia mas chiquita y mas abajo). Se prueban las dos formas y
    // se queda con la que de verdad cae sobre los huesos.
    Vector3[] VerticesEnMundo(SkinnedMeshRenderer smr)
    {
        Transform tr = smr.transform;
        Mesh m1 = new Mesh(); smr.BakeMesh(m1, true);
        Mesh m2 = new Mesh(); smr.BakeMesh(m2, false);
        Vector3[] a = m1.vertices, b = m2.vertices;
        Destroy(m1); Destroy(m2);
        Matrix4x4 mundo = tr.localToWorldMatrix;
        Vector3[] opA = new Vector3[a.Length], opB = new Vector3[b.Length], opC = new Vector3[b.Length];
        for (int i = 0; i < a.Length; i++) opA[i] = tr.position + tr.rotation * a[i];
        for (int i = 0; i < b.Length; i++) { opB[i] = mundo.MultiplyPoint3x4(b[i]); opC[i] = tr.position + tr.rotation * b[i]; }

        // Huesos de referencia: cabeza, manos y pies
        List<Vector3> refs = new List<Vector3>();
        foreach (HumanBodyBones hb in new[] { HumanBodyBones.Head, HumanBodyBones.LeftHand, HumanBodyBones.RightHand, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm })
        {
            Transform t = animador.GetBoneTransform(hb);
            if (t != null) refs.Add(t.position);
        }
        float eA = Error(opA, refs), eB = Error(opB, refs), eC = Error(opC, refs);
        Vector3[] mejor = opA; float e = eA;
        if (eB < e) { mejor = opB; e = eB; }
        if (eC < e) { mejor = opC; e = eC; }
        return mejor;
    }

    // Que tan lejos queda cada hueso del vertice mas cercano (en promedio)
    static float Error(Vector3[] puntos, List<Vector3> huesos)
    {
        if (huesos.Count == 0 || puntos.Length == 0) return float.MaxValue;
        float suma = 0f;
        foreach (Vector3 h in huesos)
        {
            float min = float.MaxValue;
            for (int i = 0; i < puntos.Length; i += 3) { float d = (puntos[i] - h).sqrMagnitude; if (d < min) min = d; }
            suma += Mathf.Sqrt(min);
        }
        return suma / huesos.Count;
    }

    void CrearPieza(Parte parte, Transform hueso, List<Vector3> lista, Quaternion marco, bool caja, Transform hacia)
    {
        Quaternion inv = Quaternion.Inverse(marco);
        Vector3 origen = hueso.position;
        int n = lista.Count;
        float[] xs = new float[n], ys = new float[n], zs = new float[n];
        for (int i = 0; i < n; i++)
        {
            Vector3 l = inv * (lista[i] - origen);
            xs[i] = l.x; ys[i] = l.y; zs[i] = l.z;
        }
        // Recortar un poquito los extremos para que un vertice suelto no infle la pieza
        float x0 = Percentil(xs, 0.03f), x1 = Percentil(xs, 0.97f);
        float y0 = Percentil(ys, 0.02f), y1 = Percentil(ys, 0.98f);
        float z0 = Percentil(zs, 0.03f), z1 = Percentil(zs, 0.97f);

        Vector3 centroMarco;
        Vector3 tam;
        if (caja)
        {
            centroMarco = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
            tam = new Vector3(x1 - x0, y1 - y0, z1 - z0);
        }
        else
        {
            float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
            float[] radios = new float[n];
            for (int i = 0; i < n; i++) radios[i] = new Vector2(xs[i] - cx, zs[i] - cz).magnitude;
            float radio = Percentil(radios, 0.85f);
            // Las capsulas van solo hasta la siguiente articulacion (no se montan sobre la otra pieza)
            if (hacia != null)
            {
                float largo = (inv * (hacia.position - origen)).y;
                y1 = Mathf.Min(y1, largo + radio * 0.3f);
                y0 = Mathf.Max(y0, -radio * 0.6f);
            }
            centroMarco = new Vector3(cx, (y0 + y1) * 0.5f, cz);
            tam = new Vector3(radio, Mathf.Max(radio * 2f, y1 - y0 + radio * 0.6f), 0f);
        }
        if (tam.x < 0.01f || tam.y < 0.01f) return;

        bool esCabeza = parte == Parte.Cabeza;
        // El ancla va pegada al hueso y sigue la animacion. La colision NO cuelga del hueso:
        // va suelta en el jefe (escala 1) y copia al ancla cada cuadro. Asi la fisica no se
        // desfasa por las escalas raras de los huesos del modelo.
        GameObject ancla = new GameObject("Ancla_" + hueso.name);
        ancla.transform.SetParent(hueso, false);
        ancla.transform.position = origen + marco * centroMarco;
        ancla.transform.rotation = marco;

        GameObject g = new GameObject(esCabeza ? ZonasDano.NombreZona : "Hitbox_" + hueso.name);
        g.layer = gameObject.layer;
        g.transform.SetParent(transform, false);
        g.transform.SetPositionAndRotation(ancla.transform.position, ancla.transform.rotation);
        float esc = Mathf.Max(0.0001f, g.transform.lossyScale.x);

        Pieza pz = new Pieza { parte = parte, hueso = hueso, caja = caja };
        if (caja)
        {
            BoxCollider b = g.AddComponent<BoxCollider>();
            b.isTrigger = true;
            pz.col = b;
            pz.tamBase = tam / esc;
        }
        else
        {
            CapsuleCollider c = g.AddComponent<CapsuleCollider>();
            c.isTrigger = true;
            c.direction = 1;
            pz.col = c;
            pz.tamBase = new Vector3(tam.x / esc, tam.y / esc, 0f);
        }
        pz.dano = g.AddComponent<Damageable>();
        pz.ancla = ancla.transform;
        piezas.Add(pz);
    }

    static float Percentil(float[] valores, float p)
    {
        float[] copia = (float[])valores.Clone();
        System.Array.Sort(copia);
        int i = Mathf.Clamp(Mathf.RoundToInt(p * (copia.Length - 1)), 0, copia.Length - 1);
        return copia[i];
    }

    float Grosor(Parte p)
    {
        if (ajuste == null) return 1f;
        float g = ajuste.grosor;
        switch (p)
        {
            case Parte.Cabeza: return g * ajuste.grosorCabeza;
            case Parte.Torso: return g * ajuste.grosorTorso;
            case Parte.Brazos: return g * ajuste.grosorBrazos;
            default: return g * ajuste.grosorPiernas;
        }
    }

    float Multiplicador(Parte p)
    {
        if (ajuste == null) return p == Parte.Cabeza ? 2f : 1f;
        switch (p)
        {
            case Parte.Cabeza: return ajuste.multiplicador;
            case Parte.Torso: return ajuste.multiplicadorTorso;
            case Parte.Brazos: return ajuste.multiplicadorBrazos;
            default: return ajuste.multiplicadorPiernas;
        }
    }

    // Aplicar grosor y dano (se puede cambiar en vivo mientras se juega)
    void Aplicar()
    {
        foreach (Pieza pz in piezas)
        {
            float g = Grosor(pz.parte);
            if (pz.caja) ((BoxCollider)pz.col).size = pz.tamBase * g;
            else
            {
                CapsuleCollider c = (CapsuleCollider)pz.col;
                c.radius = pz.tamBase.x * g;
                c.height = Mathf.Max(c.radius * 2f, pz.tamBase.y + pz.tamBase.x * (g - 1f) * 2f);
            }
            if (pz.dano != null) pz.dano.DamageMultiplier = Multiplicador(pz.parte);
            if (pz.ver != null) AjustarFigura(pz);
        }
    }

    void LateUpdate()
    {
        if (muerto || piezas.Count == 0 || ajuste == null) return;
        // Las colisiones siguen a sus anclas (pegadas a los huesos)
        foreach (Pieza pz in piezas)
            if (pz.col != null && pz.ancla != null)
                pz.col.transform.SetPositionAndRotation(pz.ancla.position, pz.ancla.rotation);
        // Que la fisica vea las piezas donde se dibujan
        Physics.SyncTransforms();

        float firma = ajuste.grosor * 7f + ajuste.grosorCabeza * 13f + ajuste.grosorTorso * 17f + ajuste.grosorBrazos * 19f + ajuste.grosorPiernas * 23f
                    + ajuste.multiplicador * 29f + ajuste.multiplicadorTorso * 31f + ajuste.multiplicadorBrazos * 37f + ajuste.multiplicadorPiernas * 41f;
        if (!Mathf.Approximately(firma, ultimoGrosor)) { ultimoGrosor = firma; Aplicar(); }
        if (ajuste.mostrar != viendo) MostrarFiguras(ajuste.mostrar);
    }

    // ---------------------------------------------------------------
    // Ver la hitbox en el juego
    // ---------------------------------------------------------------

    void MostrarFiguras(bool mostrar)
    {
        viendo = mostrar;
        foreach (Pieza pz in piezas)
        {
            if (mostrar && pz.ver == null)
            {
                Color c = pz.parte == Parte.Cabeza ? new Color(1f, 0.15f, 0.1f, 0.35f)
                        : pz.parte == Parte.Torso ? new Color(0.2f, 1f, 0.3f, 0.25f)
                        : pz.parte == Parte.Brazos ? new Color(1f, 0.85f, 0.2f, 0.3f)
                        : new Color(0.3f, 0.55f, 1f, 0.3f);
                pz.ver = Figura(pz.caja ? PrimitiveType.Cube : PrimitiveType.Capsule, pz.col.transform, c);
                AjustarFigura(pz);
            }
            if (pz.ver != null) pz.ver.gameObject.SetActive(mostrar);
        }
    }

    static void AjustarFigura(Pieza pz)
    {
        if (pz.caja)
        {
            BoxCollider b = (BoxCollider)pz.col;
            pz.ver.localPosition = b.center;
            pz.ver.localScale = b.size;
        }
        else
        {
            CapsuleCollider c = (CapsuleCollider)pz.col;
            pz.ver.localPosition = c.center;
            pz.ver.localScale = new Vector3(c.radius * 2f, c.height * 0.5f, c.radius * 2f);
        }
        pz.ver.localRotation = Quaternion.identity;
    }

    static Transform Figura(PrimitiveType forma, Transform padre, Color color)
    {
        GameObject g = GameObject.CreatePrimitive(forma);
        g.name = "VerHitbox";
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(padre, false);
        // Se dibuja ENCIMA de todo (aunque este dentro del cuerpo), para ver la pieza completa
        Material m;
        Shader encima = Shader.Find("Hidden/Internal-Colored");
        if (encima != null)
        {
            m = new Material(encima);
            m.SetColor("_Color", color);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Back);
            m.SetInt("_ZWrite", 0);
            m.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Overlay;
        }
        else
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.SetColor("_BaseColor", color);
        }
        MeshRenderer r = g.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return g.transform;
    }
}
