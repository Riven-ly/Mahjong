using DG.Tweening;
using System;
using UnityEngine;


public class AdManager : MonoBehaviour
{
    [Flags]
    internal enum FullscreenAdType
    {
        None = 0,
        Rewarded = 1,
        Interstitial = 2
    }

    private static FullscreenAdType activeFullscreenAds;
    private static bool fullscreenAdWasDisplayed;

    internal static event Action FullscreenAdStarted;
    internal static event Action<bool> FullscreenAdEnded;

    public static AdManager Instance;

    public static bool ShowAdIcon = true;
    public static bool RequiresRewardedAd => GameManager.Instance.playerInfo.level >= 5;
    //-----------------------------------------------------------
    public ApplovinMaxRewardOperator applovinMaxRewardOperator;
    public ApplovinMaxInterstitialOperator applovinMaxInterstitialOperator;
    //private string SDK_key = "PbbJng_h8aD16wZWrSaHN5gtVDExorX-b1ywfx8Gal1WlU7kvbWVDpzsPARTTLwex_cbeU8SGZanUXSoA1WDMx";//����
    private string SDK_key = "HK/ty6sEuJZxApkGSJLXJVce+fSh1+/94j9P7LzNTYgtV0ukP77sxULxX42BJ1uYMzy3E8fzhS4/+JFwbui3IaHkoZGo6I8k6/Al0ZHXXSIAzcowAgrQV+5MBAqe4wEf2FXpDxMR64Y=";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetFullscreenAdState()
    {
        activeFullscreenAds = FullscreenAdType.None;
        fullscreenAdWasDisplayed = false;
    }

    internal static void BeginFullscreenAd(FullscreenAdType type)
    {
        bool wasActive = activeFullscreenAds != FullscreenAdType.None;
        activeFullscreenAds |= type;
        if (!wasActive)
        {
            FullscreenAdStarted?.Invoke();
        }
    }

    internal static void EndFullscreenAd(FullscreenAdType type, bool wasDisplayed)
    {
        if ((activeFullscreenAds & type) == FullscreenAdType.None)
        {
            return;
        }

        fullscreenAdWasDisplayed |= wasDisplayed;
        activeFullscreenAds &= ~type;
        if (activeFullscreenAds == FullscreenAdType.None)
        {
            bool adWasDisplayed = fullscreenAdWasDisplayed;
            fullscreenAdWasDisplayed = false;
            FullscreenAdEnded?.Invoke(adWasDisplayed);
        }
    }

    private void Awake()
    {
        Instance = this;
        Init();
    }

    public void Init()
    {
        Debug.Log("Max SDK init");

        MaxSdkCallbacks.OnSdkInitializedEvent += (MaxSdk.SdkConfiguration sdkConfiguration) =>
        {
            Debug.Log("Max SDK succes");
            applovinMaxRewardOperator.Init();
            applovinMaxInterstitialOperator.Init();
        };

        string decryptedSdkKey = EncryptSDKKey.DecryptWithRandomSalt(SDK_key);
        //Debug.Log("���ܽ������ԭԭֵ����" + decryptedSdkKey);
        MaxSdk.SetSdkKey(decryptedSdkKey);
        MaxSdk.InitializeSdk();
    }

    /// <summary>
    /// �������(��)
    /// </summary>
    public void ShowRewardedAd(string _page_id, Action _rewardCallback, Action _displayErrorCallback)
    {
        if (RequiresRewardedAd)
        {
            applovinMaxRewardOperator.RewardReceivedCallback = _rewardCallback;
            applovinMaxRewardOperator.RewardDisplayErrorCallback = _displayErrorCallback;
            applovinMaxRewardOperator.ShowRewardedAd();
        }
        else
        {
            _rewardCallback?.Invoke();
        }

    }

    /// <summary>
    /// �������(��)
    /// </summary>
    public void ShowRewardedAd2(string _page_id, Action _rewardCallback, Action _displayErrorCallback)
    {
        DOTween.Sequence().AppendInterval(0.5F).AppendCallback(() =>
        {
            _rewardCallback?.Invoke();

        });
    }

    /// <summary>
    /// �������
    /// </summary>
    public void OnClickInterstitialAd(string _page_id, bool isClick = true)
    {
        applovinMaxInterstitialOperator.OnClickInterstitialAd(isClick);
    }


}
