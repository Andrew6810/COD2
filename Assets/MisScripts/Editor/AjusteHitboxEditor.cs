using UnityEditor;
using UnityEngine;

// Botones en el ajuste de la hitbox (Herramientas > Hitbox del jefe)
[CustomEditor(typeof(AjusteHitbox))]
public class AjusteHitboxEditor : Editor
{
    public override void OnInspectorGUI()
    {
        JefeColoso jefe = Application.isPlaying ? JefeColoso.Activo : null;

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Abelardo (EL COLOSO)", EditorStyles.boldLabel);
        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox("Denle Play (con Ronda Jefe = 1 en el GestorRondas) para usar estos botones.", MessageType.Info);
        }
        else if (jefe == null)
        {
            EditorGUILayout.HelpBox("Todavia no ha salido el jefe.", MessageType.Info);
        }
        else
        {
            GUI.backgroundColor = jefe.EnPoseT ? new Color(1f, 0.6f, 0.5f) : new Color(0.6f, 1f, 0.6f);
            if (GUILayout.Button(jefe.EnPoseT ? "SOLTAR A ABELARDO (que vuelva a pelear)" : "PONER A ABELARDO EN POSE T (quieto)", GUILayout.Height(34)))
            {
                jefe.PoseT(!jefe.EnPoseT);
                SceneView.RepaintAll();
            }
            GUI.backgroundColor = Color.white;

            using (new EditorGUI.DisabledScope(!jefe.EnPoseT))
            {
                if (GUILayout.Button("Volver a medir la hitbox en esta pose", GUILayout.Height(24)))
                {
                    HitboxModelo hm = jefe.GetComponent<HitboxModelo>();
                    if (hm != null) hm.Rearmar();
                }
            }
            if (jefe.EnPoseT)
                EditorGUILayout.HelpBox("Abelardo esta quieto con los brazos abiertos. Miren la pestana Scene y muevan los grosores de abajo. " +
                                        "En pose T la medida sale mas exacta: si quieren, denle a \"Volver a medir\".", MessageType.None);
        }

        EditorGUILayout.Space(8);
        DrawDefaultInspector();

        // Que el boton se actualice mientras se juega
        if (Application.isPlaying) Repaint();
    }
}
