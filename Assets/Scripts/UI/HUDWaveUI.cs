using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Drives the HUDUI.pen Wave Indicator (top-center) and Wave Incoming Popup (prep phase countdown)
/// inside HUD Canvas/HUDRoot from DarkzoneManager and DarkzoneWaveManager events.
/// </summary>
public class HUDWaveUI : MonoBehaviour
{
    [Header("Wave Indicator (Top Center)")]
    [SerializeField] private GameObject waveIndicatorRoot;
    [SerializeField] private Image indicatorAccentBar;
    [SerializeField] private Image indicatorIcon;
    [SerializeField] private TextMeshProUGUI waveLabelText;
    [SerializeField] private TextMeshProUGUI waveNumberText;
    [SerializeField] private TextMeshProUGUI waveStatusText;

    [Header("Wave Incoming Popup (Prep Phase)")]
    [SerializeField] private GameObject incomingPopupRoot;
    [SerializeField] private CanvasGroup incomingPopupCanvasGroup;
    [SerializeField] private Image popupAlertDot;
    [SerializeField] private TextMeshProUGUI popupAlertLabel;
    [SerializeField] private TextMeshProUGUI popupPhaseText;
    [SerializeField] private TextMeshProUGUI popupNextLabel;
    [SerializeField] private TextMeshProUGUI popupNextWaveText;
    [SerializeField] private TextMeshProUGUI popupCountdownValue;
    [SerializeField] private RectTransform popupCountdownFillRect;

    private static readonly Color AccentGreen = new Color(0.133f, 0.773f, 0.369f, 1f); // #22C55E
    private static readonly Color TextPrimary = new Color(0.945f, 0.953f, 0.961f, 1f); // #F1F3F5
    private static readonly Color TextMuted   = new Color(0.310f, 0.333f, 0.369f, 1f); // #4F555E

    private DarkzoneManager boundDarkzoneManager;
    private DarkzoneWaveManager boundWaveManager;
    private float popupAlpha;

    private void Start()
    {
        TryBindManagers();
        RefreshAll();
    }

    private void OnDestroy()
    {
        UnbindManagers();
    }

    private void LateUpdate()
    {
        if (boundDarkzoneManager == null || boundWaveManager == null)
        {
            bool hadBoth = boundDarkzoneManager != null && boundWaveManager != null;
            TryBindManagers();
            if (!hadBoth && (boundDarkzoneManager != null || boundWaveManager != null))
                RefreshAll();
        }

        if (incomingPopupRoot != null && incomingPopupCanvasGroup != null)
        {
            bool shouldShowPopup = ShouldShowIncomingPopup();
            float targetAlpha = shouldShowPopup ? 1f : 0f;

            if (shouldShowPopup && !incomingPopupRoot.activeSelf)
                incomingPopupRoot.SetActive(true);

            popupAlpha = Mathf.MoveTowards(popupAlpha, targetAlpha, Time.unscaledDeltaTime * 8f);
            incomingPopupCanvasGroup.alpha = popupAlpha;

            if (!shouldShowPopup && popupAlpha <= 0.01f && incomingPopupRoot.activeSelf)
                incomingPopupRoot.SetActive(false);
        }
    }

    private void TryBindManagers()
    {
        if (boundDarkzoneManager == null && DarkzoneManager.Instance != null)
        {
            boundDarkzoneManager = DarkzoneManager.Instance;
            boundDarkzoneManager.OnPlayerEnteredZone += HandleZoneVisibilityChanged;
            boundDarkzoneManager.OnPlayerLeftZone += HandleZoneVisibilityChanged;
        }

        DarkzoneWaveManager wm = DarkzoneWaveManager.Instance
            ?? (boundDarkzoneManager != null ? boundDarkzoneManager.WaveManager : null);

        if (boundWaveManager == null && wm != null)
        {
            boundWaveManager = wm;
            boundWaveManager.OnPrepPhaseStarted += HandlePrepPhaseStarted;
            boundWaveManager.OnPrepPhaseTick += HandlePrepPhaseTick;
            boundWaveManager.OnWaveStarted += HandleWaveStarted;
            boundWaveManager.OnWaveProgressChanged += HandleWaveProgressChanged;
            boundWaveManager.OnWaveCompleted += HandleWaveCompleted;
            boundWaveManager.OnEvacUnlocked += HandleEvacUnlocked;
            boundWaveManager.OnWavesReset += HandleWavesReset;
        }
    }

    private void UnbindManagers()
    {
        if (boundDarkzoneManager != null)
        {
            boundDarkzoneManager.OnPlayerEnteredZone -= HandleZoneVisibilityChanged;
            boundDarkzoneManager.OnPlayerLeftZone -= HandleZoneVisibilityChanged;
            boundDarkzoneManager = null;
        }

        if (boundWaveManager != null)
        {
            boundWaveManager.OnPrepPhaseStarted -= HandlePrepPhaseStarted;
            boundWaveManager.OnPrepPhaseTick -= HandlePrepPhaseTick;
            boundWaveManager.OnWaveStarted -= HandleWaveStarted;
            boundWaveManager.OnWaveProgressChanged -= HandleWaveProgressChanged;
            boundWaveManager.OnWaveCompleted -= HandleWaveCompleted;
            boundWaveManager.OnEvacUnlocked -= HandleEvacUnlocked;
            boundWaveManager.OnWavesReset -= HandleWavesReset;
            boundWaveManager = null;
        }
    }

    private void HandleZoneVisibilityChanged() => RefreshAll();
    private void HandlePrepPhaseStarted(int nextWave, float duration) => RefreshAll();
    private void HandlePrepPhaseTick(int nextWave, float remaining, float duration) => UpdatePrepPopup(nextWave, remaining, duration);
    private void HandleWaveStarted(int waveNumber, int totalEnemies) => RefreshAll();
    private void HandleWaveProgressChanged(int remaining, int total) => UpdateWaveIndicator();
    private void HandleWaveCompleted(int completedWave) => RefreshAll();
    private void HandleEvacUnlocked() => RefreshAll();
    private void HandleWavesReset() => RefreshAll();

    private bool IsInZone()
    {
        return DarkzoneManager.Instance != null && DarkzoneManager.Instance.IsPlayerInZone;
    }

    private bool ShouldShowIncomingPopup()
    {
        return IsInZone()
            && boundWaveManager != null
            && boundWaveManager.CurrentPhase == DarkzoneWaveManager.WavePhase.Prep;
    }

    public void RefreshAll()
    {
        bool inZone = IsInZone();

        if (waveIndicatorRoot != null)
            waveIndicatorRoot.SetActive(inZone);

        if (!inZone)
        {
            popupAlpha = 0f;
            if (incomingPopupCanvasGroup != null)
                incomingPopupCanvasGroup.alpha = 0f;
            if (incomingPopupRoot != null)
                incomingPopupRoot.SetActive(false);
            return;
        }

        UpdateWaveIndicator();

        if (boundWaveManager != null && boundWaveManager.CurrentPhase == DarkzoneWaveManager.WavePhase.Prep)
        {
            if (incomingPopupRoot != null && !incomingPopupRoot.activeSelf)
                incomingPopupRoot.SetActive(true);
            UpdatePrepPopup(boundWaveManager.NextWave, boundWaveManager.PrepTimeRemaining, boundWaveManager.PrepDuration);
        }
    }

    private void UpdateWaveIndicator()
    {
        if (waveIndicatorRoot == null)
            return;

        if (!IsInZone() || boundWaveManager == null)
            return;

        bool evacUnlocked = boundWaveManager.IsEvacUnlocked;
        DarkzoneWaveManager.WavePhase phase = boundWaveManager.CurrentPhase;
        int displayWave = phase == DarkzoneWaveManager.WavePhase.Prep && boundWaveManager.CurrentWave == 0
            ? Mathf.Max(1, boundWaveManager.NextWave)
            : Mathf.Max(1, boundWaveManager.CurrentWave);

        if (waveNumberText != null)
        {
            waveNumberText.text = $"WAVE {displayWave:00}";
            waveNumberText.color = TextPrimary;
        }

        if (waveLabelText != null)
        {
            if (evacUnlocked)
                waveLabelText.text = "EVAC AVAILABLE";
            else if (phase == DarkzoneWaveManager.WavePhase.Prep)
                waveLabelText.text = "PREP PHASE";
            else
                waveLabelText.text = "CURRENT WAVE";

            waveLabelText.color = evacUnlocked ? AccentGreen : TextMuted;
        }

        if (waveStatusText != null)
        {
            if (phase == DarkzoneWaveManager.WavePhase.Prep)
            {
                waveStatusText.text = evacUnlocked ? "EVAC READY" : "INCOMING";
                waveStatusText.color = evacUnlocked ? AccentGreen : TextMuted;
            }
            else if (phase == DarkzoneWaveManager.WavePhase.Combat)
            {
                int remaining = boundWaveManager.RemainingWaveEnemies;
                string hostilesLabel = remaining == 1 ? "1 HOSTILE" : $"{remaining} HOSTILES";
                waveStatusText.text = evacUnlocked ? $"{hostilesLabel} • EVAC READY" : hostilesLabel;
                waveStatusText.color = evacUnlocked ? AccentGreen : TextMuted;
            }
            else
            {
                waveStatusText.text = "STANDBY";
                waveStatusText.color = TextMuted;
            }
        }

        if (indicatorAccentBar != null)
            indicatorAccentBar.color = AccentGreen;
        if (indicatorIcon != null)
            indicatorIcon.color = AccentGreen;
    }

    private void UpdatePrepPopup(int nextWave, float remaining, float duration)
    {
        if (incomingPopupRoot == null)
            return;

        if (popupAlertLabel != null)
            popupAlertLabel.text = "INCOMING // ALERT";

        if (popupPhaseText != null)
        {
            bool evacUnlocked = boundWaveManager != null && boundWaveManager.IsEvacUnlocked;
            popupPhaseText.text = evacUnlocked ? "EVAC READY" : "PREP PHASE";
        }

        if (popupNextLabel != null)
            popupNextLabel.text = "NEXT THREAT";

        if (popupNextWaveText != null)
            popupNextWaveText.text = $"WAVE {Mathf.Max(1, nextWave):00}";

        if (popupCountdownValue != null)
        {
            int ceilSeconds = Mathf.Max(0, Mathf.CeilToInt(remaining));
            int mins = ceilSeconds / 60;
            int secs = ceilSeconds % 60;
            popupCountdownValue.text = $"{mins:00}:{secs:00}";
        }

        if (popupCountdownFillRect != null)
        {
            float frac = duration > 0.0001f ? Mathf.Clamp01(remaining / duration) : 0f;
            popupCountdownFillRect.anchorMin = new Vector2(0f, 0f);
            popupCountdownFillRect.anchorMax = new Vector2(frac, 1f);
            popupCountdownFillRect.offsetMin = Vector2.zero;
            popupCountdownFillRect.offsetMax = Vector2.zero;
        }
    }
}
