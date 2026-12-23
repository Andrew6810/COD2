using System.Collections.Generic;
using UnityEngine;
using Unity.FPS.Game;

// Fuego de la botella de aguardiente: quema a los que esten adentro unos segundos.
// Lo crea GranadaLanzada al romperse el molotov.
public class FuegoArea : MonoBehaviour
{
    GameObject lanzador;
    float radio, fin, danoPorSegundo;
    float proximoDano;
    Light luz;
    ParticleSystem llamas;

    public void Iniciar(GameObject quien, float r, float duracion, float dps)
    {
        lanzador = quien;
        radio = r;
        fin = Time.time + duracion;
        danoPorSegundo = dps;

        luz = gameObject.AddComponent<Light>();
        luz.type = LightType.Point;
        luz.color = new Color(1f, 0.55f, 0.2f);
        luz.range = radio * 2.8f;
        luz.shadows = LightShadows.None;
        transform.position += Vector3.up * 0.05f;

        llamas = GranadaLanzada.Chispas(transform, 70f, new Color(1f, 0.6f, 0.15f), 1.1f, 1f);
        var main = llamas.main;
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
        main.gravityModifier = -0.35f;   // las llamas suben
        var forma = llamas.shape;
        forma.shapeType = ParticleSystemShapeType.Circle;
        forma.radius = radio * 0.85f;
        forma.rotation = new Vector3(-90f, 0f, 0f);
        var color = llamas.colorOverLifetime;
        color.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.9f, 0.4f), 0f), new GradientColorKey(new Color(1f, 0.4f, 0.1f), 0.5f), new GradientColorKey(new Color(0.25f, 0.1f, 0.05f), 1f) },
            new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
        color.color = g;
        var tam = llamas.sizeOverLifetime;
        tam.enabled = true;
        tam.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
    }

    void Update()
    {
        float queda = fin - Time.time;
        if (luz != null) luz.intensity = (2.5f + Mathf.PerlinNoise(Time.time * 12f, 3f) * 2f) * Mathf.Clamp01(queda);
        if (queda <= 0f)
        {
            if (llamas != null) { var e = llamas.emission; e.rateOverTime = 0f; }
            Destroy(gameObject, 1.2f);
            enabled = false;
            return;
        }

        if (Time.time < proximoDano) return;
        proximoDano = Time.time + 0.25f;
        HashSet<Health> hechos = new HashSet<Health>();
        foreach (Collider c in Physics.OverlapSphere(transform.position + Vector3.up, radio, ~0, QueryTriggerInteraction.Collide))
        {
            Damageable d = c.GetComponent<Damageable>();
            if (d == null || d.Health == null || ZonasDano.EsCabeza(c) || !hechos.Add(d.Health)) continue;
            Vector3 p = d.Health.transform.position - transform.position; p.y = 0f;
            if (p.magnitude > radio) continue;
            HUDCriollo.ForzarArma("MOLOTOV", 0.3f);
            d.InflictDamage(danoPorSegundo * 0.25f, true, lanzador);
        }
    }
}
