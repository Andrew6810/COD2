using UnityEngine;

// Puntos del jugador: se ganan pegandole y matando enemigos,
// y se gastan en la armeria. Se reinician al empezar cada partida.
public static class Puntos
{
    public static int Total { get; private set; }
    // Todo lo ganado en la partida (aunque se haya gastado), para la pantalla final
    public static int TotalGanado { get; private set; }

    // Para el HUD: ultimo cambio y cuando paso (en tiempo real, aunque el juego este en pausa)
    public static int UltimoCambio { get; private set; }
    public static float TiempoCambio { get; private set; } = -100f;

    public static void Reiniciar()
    {
        Total = 0;
        TotalGanado = 0;
        UltimoCambio = 0;
        TiempoCambio = -100f;
    }

    public static void Agregar(int cantidad)
    {
        if (cantidad <= 0) return;
        Total += cantidad;
        TotalGanado += cantidad;
        UltimoCambio = cantidad;
        TiempoCambio = Time.unscaledTime;
    }

    public static bool Gastar(int cantidad)
    {
        if (cantidad > Total) return false;
        Total -= cantidad;
        UltimoCambio = -cantidad;
        TiempoCambio = Time.unscaledTime;
        return true;
    }
}
