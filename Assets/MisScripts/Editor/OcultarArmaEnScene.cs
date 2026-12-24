using UnityEditor;
using UnityEngine;

// Mientras se juega, la vista Scene no dibuja el arma y los brazos de primera persona
// (van pegados a la camara y desde afuera se ven flotando). Se ve el protagonista
// completo con su copia del arma. Al parar el Play todo vuelve como estaba.
[InitializeOnLoad]
public static class OcultarArmaEnScene
{
    const string Clave = "COD2_CapasSceneAntes";

    static OcultarArmaEnScene()
    {
        EditorApplication.playModeStateChanged -= Cambio;
        EditorApplication.playModeStateChanged += Cambio;
    }

    static void Cambio(PlayModeStateChange e)
    {
        int capa = LayerMask.NameToLayer("FirstPersonWeapon");
        if (capa < 0) return;
        if (e == PlayModeStateChange.EnteredPlayMode)
        {
            SessionState.SetInt(Clave, Tools.visibleLayers);
            Tools.visibleLayers &= ~(1 << capa);
        }
        else if (e == PlayModeStateChange.ExitingPlayMode)
        {
            int antes = SessionState.GetInt(Clave, Tools.visibleLayers | (1 << capa));
            Tools.visibleLayers = antes | (1 << capa);
        }
    }
}
