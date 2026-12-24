using UnityEngine;

// Estadisticas de la partida para la pantalla final.
public static class Estadisticas
{
    public static int Bajas, BajasCabeza, Jefes, Machetazos, Granadas, GranadasDevueltas;
    public static int Disparos, Impactos, ImpactosCabeza;
    public static float DanoHecho, DanoRecibido;
    public static int RachaActual, MejorRacha;
    public static float Inicio;

    public static float Precision => Disparos > 0 ? Mathf.Clamp01((float)Impactos / Disparos) : 0f;
    public static float Duracion => Time.time - Inicio;

    public static void Reiniciar()
    {
        Bajas = BajasCabeza = Jefes = Machetazos = Granadas = GranadasDevueltas = 0;
        Disparos = Impactos = ImpactosCabeza = 0;
        DanoHecho = DanoRecibido = 0f;
        RachaActual = MejorRacha = 0;
        Inicio = Time.time;
    }

    public static void RegistrarBaja(bool esJefe, bool cabeza)
    {
        Bajas++;
        if (esJefe) Jefes++;
        if (cabeza) BajasCabeza++;
        RachaActual++;
        if (RachaActual > MejorRacha) MejorRacha = RachaActual;
    }

    public static void JugadorHerido(float dano)
    {
        DanoRecibido += dano;
        RachaActual = 0;
    }
}
