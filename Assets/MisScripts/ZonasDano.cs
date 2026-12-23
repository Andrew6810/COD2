using UnityEngine;
using Unity.FPS.Game;

// Tiros a la cabeza: le pone a cada enemigo una zona en la cabeza que recibe
// mas dano, y achica la colision del cuerpo para que la cabeza quede por fuera.
// La agregan solos el GestorRondas (soldados) y JefeColoso (jefe).
public class ZonasDano : MonoBehaviour
{
    public const string NombreZona = "ZonaCabeza";
    public float multiplicadorCabeza = 2.5f;

    Collider zona;

    // Ajuste a mano (solo el jefe lo usa): Herramientas > Hitbox del jefe
    [HideInInspector] public AjusteHitbox ajuste;
    Transform huesoCabeza;
    Quaternion relacion;
    SphereCollider esfera;
    Damageable danoCabeza;
    CapsuleCollider cuerpo;          // la capsula del jefe: ahora son las piernas
    float baseCuerpo;
    Transform verEsfera, verCuerpo, verTorso;
    // Torso que sigue la columna
    Transform cadera, cuelloHueso;
    Quaternion relCadera, relCuello;
    CapsuleCollider torso;
    Damageable danoTorso, danoPiernas;
    bool muerto;

    public static bool EsCabeza(Collider c) => c != null && c.name == NombreZona;

    System.Collections.IEnumerator Start()
    {
        // Esperar a que el cuerpo este listo (cambio de modelo, accesorios...)
        yield return null;

        Animator a = null;
        AnimadorSoldado anim = GetComponent<AnimadorSoldado>();
        if (anim != null) a = anim.animador;
        if (a == null) a = GetComponentInChildren<Animator>();
        if (a == null || !a.isHuman) yield break;

        // El jefe usa la hitbox pegada al modelo (una pieza por hueso)
        if (ajuste != null)
        {
            HitboxModelo hm = gameObject.AddComponent<HitboxModelo>();
            hm.ajuste = ajuste;
            hm.animador = a;
            yield break;
        }

        Transform cabeza = a.GetBoneTransform(HumanBodyBones.Head);
        Transform cuello = a.GetBoneTransform(HumanBodyBones.Neck);
        if (cabeza == null) yield break;

        // Tamano de la cabeza (Mixamo trae el hueso "HeadTop_End")
        Transform huesoTope = null;
        foreach (Transform t in cabeza.GetComponentsInChildren<Transform>())
            if (t.name.ToLower().Contains("headtop")) { huesoTope = t; break; }

        Vector3 centro;
        float radio;
        if (huesoTope != null)
        {
            Vector3 tope = huesoTope.position;
            float tam = Mathf.Clamp(Vector3.Distance(cabeza.position, tope), 0.12f, 0.35f);
            centro = Vector3.Lerp(cabeza.position, tope, 0.45f);
            radio = tam * 0.62f;
        }
        else if (!CabezaDesdeMalla(cuello != null ? cuello : cabeza, out centro, out radio))
        {
            // Ultimo recurso
            centro = cabeza.position + Vector3.up * 0.1f;
            radio = 0.14f;
        }

        GameObject z = new GameObject(NombreZona);
        z.layer = gameObject.layer;
        z.transform.SetParent(cabeza, false);
        z.transform.position = centro;
        SphereCollider sc = z.AddComponent<SphereCollider>();
        sc.isTrigger = true;   // las balas del juego si le pegan a triggers con Damageable
        float escala = Mathf.Max(0.0001f, z.transform.lossyScale.x);
        sc.radius = radio / escala;
        Damageable d = z.AddComponent<Damageable>();
        d.DamageMultiplier = multiplicadorCabeza;
        zona = sc;
        esfera = sc;
        danoCabeza = d;
        huesoCabeza = cabeza;

        // Achicar las capsulas del cuerpo hasta el cuello
        float yCuello = Mathf.Min(cuello != null ? cuello.position.y : cabeza.position.y - 0.05f, centro.y - radio * 0.6f);
        foreach (CapsuleCollider cc in GetComponentsInChildren<CapsuleCollider>())
        {
            if (cc.isTrigger || cc.direction != 1) continue;
            Transform t = cc.transform;
            float topeLocal = t.InverseTransformPoint(new Vector3(t.position.x, yCuello, t.position.z)).y;
            float abajo = cc.center.y - cc.height * 0.5f;
            float arriba = cc.center.y + cc.height * 0.5f;
            if (topeLocal < arriba && topeLocal > abajo + cc.radius * 2f)
            {
                cc.height = topeLocal - abajo;
                cc.center = new Vector3(cc.center.x, abajo + cc.height * 0.5f, cc.center.z);
            }
        }

        Health h = GetComponent<Health>();
        if (h != null) h.OnDie += () => { muerto = true; if (zona != null) zona.enabled = false; if (torso != null) torso.enabled = false; Ver(false); };

        if (ajuste != null)
        {
            // Las medidas van respecto al jefe (x derecha, y arriba, z adelante) y luego siguen a la cabeza
            relacion = Quaternion.Inverse(cabeza.rotation) * transform.rotation;
            if (!ajuste.ajusteManual)
            {
                ajuste.desplazamiento = Quaternion.Inverse(transform.rotation) * (centro - cabeza.position);
                ajuste.radio = radio;
                ajuste.multiplicador = multiplicadorCabeza;
#if UNITY_EDITOR
                UnityEditor.EditorUtility.SetDirty(ajuste);
#endif
            }
            cuerpo = GetComponent<CapsuleCollider>();
            if (cuerpo != null) baseCuerpo = cuerpo.center.y - cuerpo.height * 0.5f;
            danoPiernas = GetComponent<Damageable>();

            // Torso: una capsula de la cadera al cuello que se dobla con el cuerpo
            cadera = a.GetBoneTransform(HumanBodyBones.Hips);
            cuelloHueso = cuello != null ? cuello : a.GetBoneTransform(HumanBodyBones.UpperChest);
            if (cuelloHueso == null) cuelloHueso = a.GetBoneTransform(HumanBodyBones.Chest);
            if (cadera != null && cuelloHueso != null)
            {
                relCadera = Quaternion.Inverse(cadera.rotation) * transform.rotation;
                relCuello = Quaternion.Inverse(cuelloHueso.rotation) * transform.rotation;
                GameObject t = new GameObject("ZonaTorso");
                t.layer = gameObject.layer;
                t.transform.SetParent(transform, false);
                torso = t.AddComponent<CapsuleCollider>();
                torso.isTrigger = true;
                torso.direction = 1;
                danoTorso = t.AddComponent<Damageable>();
            }
        }
    }

    void LateUpdate()
    {
        if (ajuste == null || esfera == null || huesoCabeza == null || muerto) return;

        // Cabeza
        Vector3 centro = huesoCabeza.position + huesoCabeza.rotation * (relacion * ajuste.desplazamiento);
        esfera.transform.position = centro;
        float escala = Mathf.Max(0.0001f, esfera.transform.lossyScale.x);
        esfera.radius = ajuste.radio / escala;
        if (danoCabeza != null) danoCabeza.DamageMultiplier = ajuste.multiplicador;

        // Torso
        float topePiernas = centro.y - ajuste.radio;
        if (torso != null && PuntosTorso(out Vector3 pA, out Vector3 pB))
        {
            Vector3 eje = pB - pA;
            float largo = eje.magnitude;
            torso.transform.position = (pA + pB) * 0.5f;
            torso.transform.rotation = largo > 0.001f ? Quaternion.FromToRotation(Vector3.up, eje / largo) : Quaternion.identity;
            torso.radius = ajuste.radioTorso;
            torso.height = largo + ajuste.radioTorso * 2f;
            if (danoTorso != null) danoTorso.DamageMultiplier = ajuste.multiplicadorTorso;
            topePiernas = Mathf.Min(pA.y, pB.y);
        }

        // Piernas: la capsula del jefe, del piso hasta donde empieza el torso
        if (cuerpo != null && cuerpo.enabled)
        {
            float tope = transform.InverseTransformPoint(new Vector3(transform.position.x, topePiernas, transform.position.z)).y;
            float r = ajuste.radioPiernas;
            float alto = Mathf.Max(r * 2f, tope - baseCuerpo);
            cuerpo.radius = r;
            cuerpo.height = alto;
            cuerpo.center = new Vector3(ajuste.piernasDesplazamiento.x, baseCuerpo + alto * 0.5f, ajuste.piernasDesplazamiento.y);
            if (danoPiernas != null) danoPiernas.DamageMultiplier = ajuste.multiplicadorPiernas;
        }

        Ver(ajuste.mostrar);
        if (ajuste.mostrar)
        {
            verEsfera.position = centro;
            verEsfera.rotation = Quaternion.identity;
            verEsfera.localScale = Vector3.one * (ajuste.radio * 2f / escala);
            if (torso != null && verTorso != null)
            {
                verTorso.position = torso.transform.position;
                verTorso.rotation = torso.transform.rotation;
                verTorso.localScale = new Vector3(torso.radius * 2f, torso.height * 0.5f, torso.radius * 2f);
            }
            if (cuerpo != null)
            {
                verCuerpo.localPosition = cuerpo.center;
                verCuerpo.localRotation = Quaternion.identity;
                verCuerpo.localScale = new Vector3(cuerpo.radius * 2f, cuerpo.height * 0.5f, cuerpo.radius * 2f);
            }
        }
    }

    // Para mover la cabeza con el raton en la ventana Scene (Editor/ManijasHitbox)
    public bool CentroCabeza(out Vector3 centro)
    {
        centro = Vector3.zero;
        if (ajuste == null || huesoCabeza == null || muerto) return false;
        centro = huesoCabeza.position + huesoCabeza.rotation * (relacion * ajuste.desplazamiento);
        return true;
    }

    // Puntas del torso (abajo en la cadera, arriba en el cuello)
    public bool PuntosTorso(out Vector3 abajo, out Vector3 arriba)
    {
        abajo = arriba = Vector3.zero;
        if (ajuste == null || cadera == null || cuelloHueso == null || muerto) return false;
        abajo = cadera.position + cadera.rotation * (relCadera * ajuste.torsoAbajo);
        arriba = cuelloHueso.position + cuelloHueso.rotation * (relCuello * ajuste.torsoArriba);
        return true;
    }

    public void MoverTorsoAbajo(Vector3 mundo)
    {
        if (ajuste != null && cadera != null)
            ajuste.torsoAbajo = Quaternion.Inverse(relCadera) * (Quaternion.Inverse(cadera.rotation) * (mundo - cadera.position));
    }

    public void MoverTorsoArriba(Vector3 mundo)
    {
        if (ajuste != null && cuelloHueso != null)
            ajuste.torsoArriba = Quaternion.Inverse(relCuello) * (Quaternion.Inverse(cuelloHueso.rotation) * (mundo - cuelloHueso.position));
    }

    // Centro de las piernas (para la manija del tamano)
    public bool CentroPiernas(out Vector3 centro)
    {
        centro = Vector3.zero;
        if (cuerpo == null || muerto) return false;
        centro = transform.TransformPoint(cuerpo.center);
        return true;
    }

    public void MoverPiernasA(Vector3 mundo)
    {
        if (ajuste == null) return;
        Vector3 local = transform.InverseTransformPoint(mundo);
        ajuste.piernasDesplazamiento = new Vector2(local.x, local.z);
    }

    public void MoverCabezaA(Vector3 mundo)
    {
        if (ajuste == null || huesoCabeza == null) return;
        ajuste.desplazamiento = Quaternion.Inverse(relacion) * (Quaternion.Inverse(huesoCabeza.rotation) * (mundo - huesoCabeza.position));
    }

    // Esfera roja y capsula verde medio transparentes para ver la hitbox en el juego
    void Ver(bool mostrar)
    {
        if (!mostrar)
        {
            if (verEsfera != null) verEsfera.gameObject.SetActive(false);
            if (verCuerpo != null) verCuerpo.gameObject.SetActive(false);
            if (verTorso != null) verTorso.gameObject.SetActive(false);
            return;
        }
        if (verEsfera == null) verEsfera = Figura(PrimitiveType.Sphere, esfera.transform, new Color(1f, 0.15f, 0.1f, 0.35f));
        if (verCuerpo == null && cuerpo != null) verCuerpo = Figura(PrimitiveType.Capsule, transform, new Color(0.25f, 0.5f, 1f, 0.22f));
        if (verTorso == null && torso != null) { verTorso = Figura(PrimitiveType.Capsule, transform, new Color(0.2f, 1f, 0.3f, 0.22f)); verTorso.SetParent(null, true); verTorso.SetParent(transform, true); }
        if (verTorso != null) verTorso.gameObject.SetActive(true);
        verEsfera.gameObject.SetActive(true);
        if (verCuerpo != null) verCuerpo.gameObject.SetActive(true);
    }

    static Transform Figura(PrimitiveType forma, Transform padre, Color color)
    {
        GameObject g = GameObject.CreatePrimitive(forma);
        g.name = "VerHitbox";
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(padre, false);
        Material m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        m.SetColor("_BaseColor", color);
        MeshRenderer r = g.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return g.transform;
    }

    // Para modelos sin hueso "HeadTop" (como los de Meshy): medir la cabeza con
    // la malla misma, usando solo los vertices que mueve el hueso del cuello o la cabeza
    // (asi no se cuelan las manos aunque esten cerca de la cara).
    bool CabezaDesdeMalla(Transform cuello, out Vector3 centro, out float radio)
    {
        centro = Vector3.zero;
        radio = 0f;
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = -min;
        Vector3 suma = Vector3.zero;
        int n = 0;
        foreach (SkinnedMeshRenderer smr in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            Mesh compartida = smr.sharedMesh;
            if (compartida == null || !smr.enabled) continue;
            Transform[] huesos = smr.bones;
            bool[] esCabeza = new bool[huesos.Length];
            bool alguno = false;
            for (int i = 0; i < huesos.Length; i++)
                if (huesos[i] != null && huesos[i].IsChildOf(cuello) && huesos[i] != cuello) { esCabeza[i] = true; alguno = true; }
            if (!alguno) continue;
            BoneWeight[] pesos = compartida.boneWeights;
            if (pesos == null || pesos.Length == 0) continue;

            Mesh m = new Mesh();
            smr.BakeMesh(m, true);
            Vector3[] v = m.vertices;
            Transform tr = smr.transform;
            int cuantos = Mathf.Min(v.Length, pesos.Length);
            for (int i = 0; i < cuantos; i++)
            {
                BoneWeight p = pesos[i];
                if (p.boneIndex0 >= esCabeza.Length || !esCabeza[p.boneIndex0] || p.weight0 < 0.5f) continue;
                Vector3 w = tr.position + tr.rotation * v[i];
                min = Vector3.Min(min, w);
                max = Vector3.Max(max, w);
                suma += w;
                n++;
            }
            Destroy(m);
        }
        if (n < 10) return false;
        Vector3 tam = max - min;
        centro = (min + max) * 0.5f;
        radio = Mathf.Clamp(Mathf.Max(tam.x, Mathf.Max(tam.y, tam.z)) * 0.5f, 0.1f, 0.45f);
        Debug.Log("[COD2] Cabeza medida con la malla en " + name + ": radio " + radio.ToString("0.00") + " m (" + n + " vertices)");
        return true;
    }
}
