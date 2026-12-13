using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SuperliminalTools.Components.Visual;

class ColliderVisualizerController : MonoBehaviour
{
#if LEGACY
    public ColliderVisualizerController(System.IntPtr ptr) : base(ptr) { }
#endif

    public static ColliderVisualizerController Instance { get; private set; }

    public bool ShowColliders { get; private set; }

    private readonly List<ColliderVisualizer> _colliders = [];

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            Debug.LogError("Duplicate ColliderVisualizerController");
            return;
        }

        Instance = this;
        ShowColliders = true;

#if LEGACY
        SceneManager.sceneLoaded += (UnityEngine.Events.UnityAction<Scene, LoadSceneMode>)OnLoadScene;
#else
        SceneManager.sceneLoaded += OnLoadScene;
#endif

    }

    public void SetCollidersVisible(bool enabled)
    {
        foreach (var collider in _colliders)
        {
            collider.enabled = enabled;
        }

        ShowColliders = enabled;
    }

#if LEGACY
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]   // managed enum parameter
#endif
    private void Add(GameObject go, ColliderVisualizer.Part kind)
    {
        var v = go.AddComponent<ColliderVisualizer>();
        v.Kind = kind;
        _colliders.Add(v);
    }

    private void OnLoadScene(Scene scene, LoadSceneMode loadSceneMode)
    {
        _colliders.Clear();

        var player = GameManager.GM.player;

        if (player != null && player.GetComponent<ColliderVisualizer>() == null)
        {
            Add(player, ColliderVisualizer.Part.PlayerCapsule);

            var lerpMantle = player.GetComponentInChildren<PlayerLerpMantle>();
            if (lerpMantle != null)
            {
                Add(lerpMantle.gameObject, ColliderVisualizer.Part.MantleCheck);
                Add(lerpMantle.transform.parent.gameObject, ColliderVisualizer.Part.MantleSpace);
            }

            SetCollidersVisible(ShowColliders);
        }
    }
}