#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Crea MenuCanvas en MainMenu.unity y cablea MainMenuController (sin UI runtime).
/// </summary>
public static class MainMenuSceneSetup
{
    const string ScenePath = "Assets/Scenes/MainMenu.unity";

    [InitializeOnLoadMethod]
    static void AutoSetupWhenMainMenuOpen()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            Scene scene = EditorSceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.path != ScenePath)
                return;

            MainMenuController controller = Object.FindAnyObjectByType<MainMenuController>();
            if (controller == null)
                return;

            SerializedObject so = new SerializedObject(controller);
            if (so.FindProperty("addressField").objectReferenceValue != null)
                return;

            Debug.Log("[MainMenuSceneSetup] MainMenu sin UI cableada → creando MenuCanvas…");
            Setup();
        };
    }

    [MenuItem("Tools/Paparazzi/Setup Main Menu Scene UI")]
    public static void Setup()
    {
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        MainMenuController controller = Object.FindAnyObjectByType<MainMenuController>();
        if (controller == null)
        {
            Debug.LogError("[MainMenuSceneSetup] No hay MainMenuController en MainMenu.unity.");
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("Main Menu UI", "No hay MainMenuController en MainMenu.unity.", "OK");
            return;
        }

        EnsureEventSystem();

        Transform existing = FindNamed(scene, "MenuCanvas");
        if (existing != null)
            Object.DestroyImmediate(existing.gameObject);

        GameObject canvasGo = BuildCanvas(controller);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        Selection.activeGameObject = canvasGo;
        Debug.Log("[MainMenuSceneSetup] MenuCanvas creado y cableado (Camerazzi).");
        if (!Application.isBatchMode)
        {
            EditorUtility.DisplayDialog(
                "Main Menu UI",
                "MenuCanvas creado y cableado en MainMenu.\nTítulo: Camerazzi.",
                "OK");
        }
    }

    static void EnsureEventSystem()
    {
        if (Object.FindAnyObjectByType<EventSystem>() != null)
            return;

        var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        Undo.RegisterCreatedObjectUndo(go, "EventSystem");
    }

    static Transform FindNamed(Scene scene, string name)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i].name == name)
                return roots[i].transform;
        }

        return null;
    }

    static GameObject BuildCanvas(MainMenuController controller)
    {
        var canvasGo = new GameObject(
            "MenuCanvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));

        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 0;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform canvasRect = canvasGo.GetComponent<RectTransform>();
        canvasRect.anchorMin = Vector2.zero;
        canvasRect.anchorMax = Vector2.one;
        canvasRect.offsetMin = Vector2.zero;
        canvasRect.offsetMax = Vector2.zero;

        Text title = CreateLabel(canvasGo.transform, "Title", "Camerazzi", new Vector2(0f, 320f), 48);
        Text status = CreateLabel(
            canvasGo.transform,
            "Status",
            "Elige un modo para empezar.",
            new Vector2(0f, 250f),
            22);

        Button localBtn = CreateButton(
            canvasGo.transform,
            "LocalButton",
            "Local (pantalla partida)",
            new Vector2(0f, 140f),
            new Vector2(460f, 56f));
        Button hostBtn = CreateButton(
            canvasGo.transform,
            "HostButton",
            "Host (abre partida)",
            new Vector2(0f, 70f),
            new Vector2(460f, 56f));
        Button joinBtn = CreateButton(
            canvasGo.transform,
            "JoinButton",
            "Unirse (Join)",
            new Vector2(0f, 0f),
            new Vector2(460f, 56f));

        InputField address = CreateAddressField(canvasGo.transform, new Vector2(0f, -70f));

        Button localhostBtn = CreateButton(
            canvasGo.transform,
            "FillLocalhostButton",
            "IP: mismo PC",
            new Vector2(-120f, -140f),
            new Vector2(200f, 44f));
        Button lanBtn = CreateButton(
            canvasGo.transform,
            "FillLanButton",
            "IP: LAN (pegar host)",
            new Vector2(120f, -140f),
            new Vector2(220f, 44f));
        Button quitBtn = CreateButton(
            canvasGo.transform,
            "QuitButton",
            "Salir del juego",
            new Vector2(0f, -210f),
            new Vector2(460f, 52f));

        Text hint = CreateLabel(canvasGo.transform, "Hint", string.Empty, new Vector2(0f, -300f), 16);
        hint.rectTransform.sizeDelta = new Vector2(1100f, 90f);

        SerializedObject so = new SerializedObject(controller);
        so.FindProperty("titleText").objectReferenceValue = title;
        so.FindProperty("addressField").objectReferenceValue = address;
        so.FindProperty("statusText").objectReferenceValue = status;
        so.FindProperty("hintText").objectReferenceValue = hint;
        so.FindProperty("localButton").objectReferenceValue = localBtn;
        so.FindProperty("hostButton").objectReferenceValue = hostBtn;
        so.FindProperty("joinButton").objectReferenceValue = joinBtn;
        so.FindProperty("fillLocalhostButton").objectReferenceValue = localhostBtn;
        so.FindProperty("fillLanButton").objectReferenceValue = lanBtn;
        so.FindProperty("quitButton").objectReferenceValue = quitBtn;
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(controller);
        return canvasGo;
    }

    static Text CreateLabel(Transform parent, string name, string text, Vector2 anchoredPos, int fontSize)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);

        Text label = go.GetComponent<Text>();
        label.text = text;
        label.alignment = TextAnchor.MiddleCenter;
        label.font = GetUiFont();
        label.fontSize = fontSize;
        label.color = Color.white;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Overflow;

        RectTransform rect = label.rectTransform;
        rect.sizeDelta = new Vector2(900f, 60f);
        rect.anchoredPosition = anchoredPos;
        return label;
    }

    static Button CreateButton(Transform parent, string name, string label, Vector2 anchoredPos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);

        Image image = go.GetComponent<Image>();
        image.color = new Color(0.15f, 0.15f, 0.18f, 0.95f);

        Button button = go.GetComponent<Button>();

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        rect.anchoredPosition = anchoredPos;

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textGo.transform.SetParent(go.transform, false);
        Text text = textGo.GetComponent<Text>();
        text.text = label;
        text.alignment = TextAnchor.MiddleCenter;
        text.font = GetUiFont();
        text.fontSize = size.y >= 56f ? 24 : 18;
        text.color = Color.white;
        text.raycastTarget = false;

        RectTransform textRect = text.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        return button;
    }

    static InputField CreateAddressField(Transform parent, Vector2 anchoredPos)
    {
        var go = new GameObject(
            "AddressField",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(InputField));
        go.transform.SetParent(parent, false);

        Image image = go.GetComponent<Image>();
        image.color = new Color(0.08f, 0.08f, 0.1f, 0.95f);

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(460f, 48f);
        rect.anchoredPosition = anchoredPos;

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textGo.transform.SetParent(go.transform, false);
        Text text = textGo.GetComponent<Text>();
        text.font = GetUiFont();
        text.fontSize = 22;
        text.color = Color.white;
        text.supportRichText = false;
        text.alignment = TextAnchor.MiddleLeft;

        RectTransform textRect = text.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(12f, 6f);
        textRect.offsetMax = new Vector2(-12f, -6f);

        var placeholderGo = new GameObject(
            "Placeholder",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Text));
        placeholderGo.transform.SetParent(go.transform, false);
        Text placeholder = placeholderGo.GetComponent<Text>();
        placeholder.font = text.font;
        placeholder.fontSize = 22;
        placeholder.fontStyle = FontStyle.Italic;
        placeholder.color = new Color(1f, 1f, 1f, 0.35f);
        placeholder.text = "IP del host (ej. 127.0.0.1 o 192.168.0.13)";
        placeholder.alignment = TextAnchor.MiddleLeft;

        RectTransform placeholderRect = placeholder.rectTransform;
        placeholderRect.anchorMin = Vector2.zero;
        placeholderRect.anchorMax = Vector2.one;
        placeholderRect.offsetMin = new Vector2(12f, 6f);
        placeholderRect.offsetMax = new Vector2(-12f, -6f);

        InputField field = go.GetComponent<InputField>();
        field.textComponent = text;
        field.placeholder = placeholder;
        field.contentType = InputField.ContentType.Standard;
        return field;
    }

    static Font GetUiFont()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font != null)
            return font;
        return Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial" }, 16);
    }
}
#endif
