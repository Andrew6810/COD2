using UnityEditor;
using UnityEngine;

// Herramientas > Hitbox del jefe: abre (o crea) el archivo con el ajuste de la cabeza
public static class MenuHitboxJefe
{
    const string Ruta = "Assets/Jefe/AjusteHitboxJefe.asset";

    [MenuItem("Herramientas/Hitbox del jefe")]
    static void Abrir()
    {
        AjusteHitbox a = AssetDatabase.LoadAssetAtPath<AjusteHitbox>(Ruta);
        if (a == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Jefe")) AssetDatabase.CreateFolder("Assets", "Jefe");
            a = ScriptableObject.CreateInstance<AjusteHitbox>();
            AssetDatabase.CreateAsset(a, Ruta);
            AssetDatabase.SaveAssets();
        }
        foreach (GestorRondas g in Object.FindObjectsByType<GestorRondas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (g.ajusteHitboxJefe == null) { g.ajusteHitboxJefe = a; EditorUtility.SetDirty(g); }
        Selection.activeObject = a;
        EditorGUIUtility.PingObject(a);
    }
}
