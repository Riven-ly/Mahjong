using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 游戏失败和槽满选择面板。
/// </summary>
public class GameLostPanel : UIBase
{
    public sealed class SlotFullOptions
    {
        public readonly Func<bool> ReturnLastTwo;
        public readonly Action Restart;

        public SlotFullOptions(Func<bool> returnLastTwo, Action restart)
        {
            ReturnLastTwo = returnLastTwo;
            Restart = restart;
        }
    }

    public Transform root;

    [SerializeField] private MultilingualText titleText;
    [SerializeField] private GameObject slotFullHeading;
    [SerializeField] private MultilingualText instructionsText;
    [SerializeField] private Button returnButton;
    [SerializeField] private Button restartButton;
    [SerializeField] private GameObject returnAdIcon;

    private SlotFullOptions slotFullOptions;
    private int returnRequestVersion;
    private bool resolving;

    private void Awake()
    {
        RectTransform rect = root.GetComponent<RectTransform>();
        float topBlockHeight = Screen.height - Screen.safeArea.yMax;
        rect.offsetMax = new Vector2(0, -topBlockHeight);
        restartButton.onClick.AddListener(OnRestartButtonClick);
        returnButton.onClick.AddListener(OnReturnButtonClick);
    }

    public override void Refresh(object data = null)
    {
        base.Refresh(data);
        returnRequestVersion++;
        slotFullOptions = data as SlotFullOptions;
        bool slotFull = slotFullOptions != null;
        bool canReturn = slotFullOptions?.ReturnLastTwo != null;

        titleText.key = slotFull ? "SlotFullTitle" : "GameLostTitle";
        titleText.UpdateText();
        instructionsText.key = slotFull ? "SlotFullMessage" : "GameLostMessage";
        instructionsText.UpdateText();
        slotFullHeading.SetActive(slotFull);
        returnAdIcon.SetActive(canReturn && AdManager.RequiresRewardedAd);
        returnButton.gameObject.SetActive(canReturn);
        SetResolving(false);

        if (!slotFull)
        {
            TrackRoundFailure();
            AudioManager.Instance.PlaySceneSingleMusic("gamelose", 0.5f);
        }
    }

    private void SetResolving(bool value)
    {
        resolving = value;
        returnButton.interactable = !value && slotFullOptions?.ReturnLastTwo != null;
        restartButton.interactable = !value;
    }

    private void OnReturnButtonClick()
    {
        if (resolving || slotFullOptions?.ReturnLastTwo == null)
            return;

        int requestVersion = ++returnRequestVersion;
        SetResolving(true);
        AudioManager.Instance.PlayBtnMusic();
        AdManager.Instance.ShowRewardedAd(
            nameof(GameLostPanel),
            () => OnReturnRewarded(requestVersion),
            () =>
            {
                if (IsCurrentReturnRequest(requestVersion))
                    SetResolving(false);
            });
    }

    private void OnReturnRewarded(int requestVersion)
    {
        if (!IsCurrentReturnRequest(requestVersion))
            return;

        returnRequestVersion++;
        if (!slotFullOptions.ReturnLastTwo())
        {
            SetResolving(false);
            return;
        }

        SetResolving(true);
        Hide();
    }

    private bool IsCurrentReturnRequest(int requestVersion)
    {
        return requestVersion == returnRequestVersion && isActiveAndEnabled && slotFullOptions != null;
    }

    private void OnRestartButtonClick()
    {
        if (resolving)
            return;

        SetResolving(true);
        returnRequestVersion++;
        AudioManager.Instance.PlayBtnMusic();
        if (slotFullOptions != null)
        {
            TrackRoundFailure();
            callback = slotFullOptions.Restart;
        }
        else
            callback = () => UIManager.Instance.GetUI<GameScenePanel>().ResetGame();
        Hide();
    }

    private static void TrackRoundFailure()
    {
        OtherSdkManager.Instance.CustomEvent("level_fail", "level_id", GameManager.Instance.playerInfo.level);
    }
}
