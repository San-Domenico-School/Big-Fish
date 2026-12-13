using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using BigFish;

/// <summary>
/// Menu: Big Fish > Add Cove Market Zone.
/// Adds a MarketZone trigger box to the middle of the map in the currently open scene,
/// then selects it so you can fit it to the cove with the Box Collider's "Edit Collider" handles.
/// </summary>
public static class CoveMarketZoneTool
{
    const string ZoneName = "Cove Market Zone";

    [MenuItem("Big Fish/Add Cove Market Zone")]
    static void AddCoveZone()
    {
        var scene = EditorSceneManager.GetActiveScene();

        // Don't make duplicates; just select the existing one.
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name != ZoneName) continue;
            Selection.activeGameObject = root;
            EditorGUIUtility.PingObject(root);
            Debug.Log($"'{ZoneName}' already exists in {scene.name}. Selected it.", root);
            return;
        }

        if (!TryGetMapBounds(scene, out Bounds map))
        {
            Debug.LogWarning("Couldn't find the map (no Terrain or level meshes) in the open scene. " +
                             "Placing the zone at the origin; move and resize it to fit the cove.");
            map = new Bounds(Vector3.zero, new Vector3(100f, 0f, 100f));
        }

        // Water height: use the boat's water level if there's a boat, otherwise the map's base.
        var boat = Object.FindAnyObjectByType<BoatController>();
        float waterY = boat != null ? boat.WaterLevel : map.min.y;

        var go = new GameObject(ZoneName);
        Undo.RegisterCreatedObjectUndo(go, "Add Cove Market Zone");
        go.transform.position = new Vector3(map.center.x, waterY, map.center.z);

        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        // Inner part of the ring: about 40% of the map's width, tall enough to catch the boat.
        box.size = new Vector3(map.size.x * 0.4f, 20f, map.size.z * 0.4f);

        go.AddComponent<MarketZone>(); // also adds the kinematic Rigidbody it needs

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = go;
        SceneView.lastActiveSceneView?.FrameSelected();
        Debug.Log($"Added '{ZoneName}' to {scene.name} at the middle of the map. " +
                  "Use the Box Collider's Edit Collider button to fit it to the cove, then save the scene.", go);
    }

    /// <summary>
    /// Puts back the market zone that was in ZPS, with the exact position, scale and
    /// collider size it had (recovered from Unity's scene backup).
    /// </summary>
    [MenuItem("Big Fish/Restore My Market Zone")]
    static void RestoreMarketZone()
    {
        const string name = "Market Zone";
        var scene = EditorSceneManager.GetActiveScene();

        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name != name) continue;
            Selection.activeGameObject = root;
            Debug.Log($"'{name}' is already in {scene.name}. Selected it.", root);
            return;
        }

        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Restore Market Zone");

        go.transform.position = new Vector3(27.524059f, -11.707f, -167.34714f);
        go.transform.rotation = Quaternion.identity;
        go.transform.localScale = Vector3.one * 5.6051f;

        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(4.4607f, 1f, 5.4157338f);
        box.center = new Vector3(-1.7303525f, 0f, 2.2078667f);

        go.AddComponent<MarketZone>(); // also adds the kinematic Rigidbody it needs

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = go;
        SceneView.lastActiveSceneView?.FrameSelected();
        Debug.Log($"Restored '{name}' in {scene.name}. Save the scene (Cmd+S) to keep it.", go);
    }

    static bool TryGetMapBounds(UnityEngine.SceneManagement.Scene scene, out Bounds bounds)
    {
        bounds = default;
        bool found = false;

        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var t in root.GetComponentsInChildren<Terrain>())
            {
                if (t.terrainData == null) continue;
                var b = new Bounds(t.transform.position + t.terrainData.size * 0.5f, t.terrainData.size);
                if (found) bounds.Encapsulate(b); else { bounds = b; found = true; }
            }
        }
        if (found) return true;

        // No terrain: use the level's meshes, skipping water planes, the boat and UI.
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                string n = r.name.ToLowerInvariant();
                if (n.Contains("water") || n.Contains("ocean")) continue;
                if (r.GetComponentInParent<BoatController>() != null) continue;
                if (r.GetComponentInParent<Canvas>() != null) continue;
                if (found) bounds.Encapsulate(r.bounds); else { bounds = r.bounds; found = true; }
            }
        }
        return found;
    }
}
