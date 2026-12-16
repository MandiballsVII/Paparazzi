using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Menú principal. La UI vive en la escena MainMenu (MenuCanvas);
/// este script solo cablea estado y acciones.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    const string GameplaySceneName = "Gameplay";
    const string GameTitle = "Camerazzi";

    [SerializeField] Text titleText;
    [SerializeField] InputField addressField;
    [SerializeField] Text statusText;
    [SerializeField] Text hintText;

    [Header("Buttons (opcional: también se pueden cablear en el Inspector)")]
    [SerializeField] Button localButton;
    [SerializeField] Button hostButton;
    [SerializeField] Button joinButton;
    [SerializeField] Button fillLocalhostButton;
    [SerializeField] Button fillLanButton;
    [SerializeField] Button quitButton;

    string address = "127.0.0.1";

    void Awake()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        address = NetworkAddressUtility.LoadLastJoinAddress("127.0.0.1");

        if (addressField == null || statusText == null)
        {
            Debug.LogError(
                "[MainMenu] Falta MenuCanvas en la escena. " +
                "Ejecuta Tools > Paparazzi > Setup Main Menu Scene UI.");
            return;
        }

        WireUi();
    }

    void WireUi()
    {
        if (titleText != null)
            titleText.text = GameTitle;

        addressField.text = address;
        addressField.onValueChanged.RemoveListener(OnAddressChanged);
        addressField.onValueChanged.AddListener(OnAddressChanged);

        WireButton(localButton, OnLocalClicked);
        WireButton(hostButton, OnHostClicked);
        WireButton(joinButton, OnJoinClicked);
        WireButton(fillLocalhostButton, OnFillLocalhostClicked);
        WireButton(fillLanButton, OnFillLanHintClicked);
        WireButton(quitButton, OnQuitClicked);

        if (hintText != null)
            hintText.text = BuildHintText();

        SetStatus("Elige un modo para empezar.");
    }

    static void WireButton(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button == null)
            return;
        button.onClick.RemoveListener(action);
        button.onClick.AddListener(action);
    }

    void OnAddressChanged(string value) => address = value;

    string BuildHintText()
    {
        string localIps = NetworkAddressUtility.FormatLocalAddressesForDisplay();
        return
            "Join usa la IP del campo. Mismo PC: 127.0.0.1  ·  Portátil→sobremesa: IP LAN del host.\n" +
            localIps + "\n" +
            "Firewall: permitir Unity/juego en redes Privadas, UDP puerto " + GameSessionConfig.DefaultPort + ".";
    }

    void SetStatus(string message)
    {
        if (statusText != null)
            statusText.text = message;
    }

    void SetAddress(string value)
    {
        address = value;
        if (addressField != null)
            addressField.text = value;
    }

    public void OnFillLocalhostClicked()
    {
        SetAddress("127.0.0.1");
        SetStatus("IP lista para mismo PC (MPPM / Editor+Build). Pulsa Unirse.");
    }

    public void OnFillLanHintClicked()
    {
        var locals = NetworkAddressUtility.GetLocalIPv4Addresses();
        if (locals.Count > 0)
        {
            SetAddress(locals[0]);
            SetStatus($"IP local detectada: {locals[0]}. En el PORTÁTIL escribe la IP del SOBREMESA (host), no esta.");
        }
        else
        {
            SetAddress("192.168.0.13");
            SetStatus("No se detectó IP. Campo puesto a 192.168.0.13 (tu sobremesa). Edítalo si cambió.");
        }
    }

    public void OnLocalClicked()
    {
        GameSessionConfig.SetLocal();
        SetStatus("Cargando modo local...");
        SceneManager.LoadScene(GameplaySceneName);
    }

    public void OnHostClicked()
    {
        GameSessionConfig.SetHost();
        string lanInfo = NetworkAddressUtility.FormatLocalAddressesForDisplay();
        SetStatus("Cargando host... " + lanInfo);
        Debug.Log(lanInfo);
        SceneManager.LoadScene(GameplaySceneName);
    }

    public void OnJoinClicked()
    {
        if (addressField != null)
            address = addressField.text;

        NetworkAddressUtility.SaveLastJoinAddress(address);
        GameSessionConfig.SetClient(address);
        SetStatus($"Conectando a {GameSessionConfig.JoinAddress}:{GameSessionConfig.DefaultPort}...");
        SceneManager.LoadScene(GameplaySceneName);
    }

    public void OnQuitClicked()
    {
        MatchSessionExit.QuitGame();
    }
}
