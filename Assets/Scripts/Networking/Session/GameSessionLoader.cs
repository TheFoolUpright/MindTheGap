
using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameSessionLoader : MonoBehaviour
{
    [Header("Role Scenes")]
    [SerializeField] private string explorerScene = "ExplorerScene";
    [SerializeField] private string navigatorScene = "NavigatorScene";

    private bool sceneLoadingStarted;
    private string loadedRoleScene;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    [SerializeField] private bool showDebugUI = false;
#endif

    private GameSessionConnection sessionConnection;

    private void Awake()
    {
        NetworkManager net = NetworkManager.Singleton;
        if (net == null)
            return;

        if (net.TryGetComponent(out sessionConnection))
            sessionConnection.BeginGame();

        // A rejoining Navigator syncs GameSession, then loads its own role scene locally.
        // Keep the Explorer's additively loaded scene out of that synchronization.
        if (net.IsHost)
            net.SceneManager.VerifySceneBeforeLoading = (_, sceneName, _) =>
                sceneName != explorerScene && sceneName != navigatorScene;
    }

    private IEnumerator Start()
    {
        NetworkManager net = NetworkManager.Singleton;

        if (net == null)
        {
            Debug.LogError(
                "GameSessionLoader: NetworkManager not found."
            );
            yield break;
        }

        // Wait until Netcode considers this instance
        // connected before deciding which scene to load.
        while (net != null && !net.IsConnectedClient)
        {
            yield return null;
        }

        if (net == null || sceneLoadingStarted || (sessionConnection != null && sessionConnection.IsLeaving))
            yield break;

        sceneLoadingStarted = true;

        // In Mind the Gap, the host is always Explorer.
        string targetScene = net.IsHost
            ? explorerScene
            : navigatorScene;

        Debug.Log(
            $"Loading local role scene: {targetScene}"
        );

        // Load the role scene alongside GameSession.
        // This is a local load, not a Netcode scene event.
        AsyncOperation operation =
            SceneManager.LoadSceneAsync(
                targetScene,
                LoadSceneMode.Additive
            );

        if (operation == null)
        {
            Debug.LogError(
                $"Could not load scene: {targetScene}"
            );
            yield break;
        }

        yield return operation;

        if (net == null || !net.IsConnectedClient || (sessionConnection != null && sessionConnection.IsLeaving))
            yield break;

        loadedRoleScene = targetScene;

        Debug.Log(
            $"Role scene loaded: {loadedRoleScene}"
        );

        // Wait for the shared GameSessionState to be available.
        while (net != null && net.IsConnectedClient &&
               (GameSessionState.Instance == null || !GameSessionState.Instance.IsSpawned))
        {
            yield return null;
        }

        // Tell the host our role scene has finished loading.
        if (net != null && net.IsConnectedClient)
            GameSessionState.Instance.ReportLocalRoleSceneLoaded();

    }
#if UNITY_EDITOR || DEVELOPMENT_BUILD

    private void OnGUI()
    {
        if (!showDebugUI)
            return;

        GUILayout.BeginArea(
            new Rect(20, 20, 350, 105),
            GUI.skin.box
        );

        GUILayout.Label("MIND THE GAP - GAME SESSION");

        GUILayout.Label(
            string.IsNullOrEmpty(loadedRoleScene)
                ? "Loading gameplay environment..."
                : $"Loaded: {loadedRoleScene}"
        );

        GUILayout.EndArea();
    }

#endif
}
