using DG.Tweening;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class PlayerInfoUI : UIBase,IEventListener
{
    [Header("Gold")]
    public Transform goldTrans;
    public Image goldIcon;
    public Text goldCnt;
    public Canvas goldCanvas;
    [Header("Diamond")]
    public Transform diamondTrans;
    public Image diamondIcon;
    public Text diamondCnt;
    public Canvas diamondCanvas;
    [Header("Tx")]
    public Transform txTrans;
    public Transform txTipsRootTrans;

    private static string goldUnit;
    private float displayedGold;

    private void Awake()
    {
        const float NotchOffsetAdjustment = 60f;
        RectTransform rect = GetComponent<RectTransform>();
        float topBlockHeight = Mathf.Max(0f, Screen.height - Screen.safeArea.yMax);
        float notchAdjustment = Mathf.Min(topBlockHeight, NotchOffsetAdjustment);
        rect.offsetMax = new Vector2(0f, -topBlockHeight + notchAdjustment);
    }

    private void OnEnable()
    {
        isOpen = false;
        EventManager.Instance.RegisterListener(GameEvent.UpdateAppATTUI, this);
    }
    private void OnDisable()
    {
        isOpen = false;
        EventManager.Instance.UnregisterListener(GameEvent.UpdateAppATTUI, this);
    }

    public override void Refresh(object data = null)
    {
        base.Refresh(data);

        RefreshGoldUI();
        RefreshDiamondUI();
    }
    public override void Hide()
    {
        base.Hide();
    }


    public void RefreshGoldUI()
    {
        displayedGold = GameManager.Instance.playerInfo.Gold;
        goldCnt.text = FormatGold(displayedGold);
    }

    private static string FormatGold(float amount)
    {
        if (goldUnit == null)
        {
            goldUnit = LanguageManager.Instance.GetText_Encrypt("Special_Diamond__unit");
        }

        return goldUnit + amount.ToString();
    }

    public void RefreshDiamondUI()
    {
        diamondCnt.text = GameManager.Instance.playerInfo.Diamond.ToString();
    }

    //------------------------------------------
    public void GoldFlyAnim(Vector3 start)
    {
        GoldCollectEffect.Instance.StartEffect(ItemType.Gold, start, goldIcon.transform.position);
        DOTween.Sequence().AppendInterval(0.8f).AppendCallback(() =>
        {
            StartGoldAnim();
        });
    }

    public void ComboGoldFlyAnim(Vector3 start, int coinCount)
    {
        GoldCollectEffect.Instance.StartEffect(ItemType.Gold, start, goldIcon.transform.position, coinCount, fromMahjongMatch: true);
        DOTween.Sequence().AppendInterval(0.8f).AppendCallback(() =>
        {
            StartGoldAnim();
        });
    }
    public void GoldCanvasTop()
    {
        goldCanvas.sortingOrder = 2510;
    }
    public void GoldCanvasRecover()
    {
        goldCanvas.sortingOrder = 2410;
    }

    public void StartGoldAnim()
    {
        goldTrans.DOKill();
        float _currentValue = displayedGold;
        float targetGold = GameManager.Instance.playerInfo.Gold;
        bool hasDecimal1 = targetGold != Mathf.RoundToInt(targetGold); // true����С����
        int unit = hasDecimal1 ? 2 : 0;

        DOTween.To(
          () => _currentValue,
          x =>
          {
              _currentValue = (float)Math.Round(x, unit);
              displayedGold = _currentValue;
              goldCnt.text = FormatGold(_currentValue);
          },
          targetGold, // Ŀ��ֵ
          1f // ʱ��
        ).SetTarget(goldTrans)
        .OnComplete(() =>
        {
            EventManager.Instance.TriggerEvent(GameEvent.GetGold);
            RefreshGoldUI();
        });
    }

    //-----------------------------------------------------

    public void DiamondFlyAnim(Vector3 start)
    {
        GoldCollectEffect.Instance.StartEffect(ItemType.Diamond, start, diamondIcon.transform.position);
        DOTween.Sequence().AppendInterval(0.8f).AppendCallback(() =>
        {
            StartDiamondAnim();
        });
    }
    public void DiamondCanvasTop()
    {
        diamondCanvas.sortingOrder = 2510;
    }
    public void DiamondCanvasRecover()
    {
        diamondCanvas.sortingOrder = 2410;
    }

    public void StartDiamondAnim()
    {
        diamondTrans.DOKill();
        float _currentValue = float.Parse(diamondCnt.text);
        float targetDiamond = GameManager.Instance.playerInfo.Diamond;
        bool hasDecimal1 = targetDiamond != Mathf.RoundToInt(targetDiamond); // true����С����
        int unit = hasDecimal1 ? 2 : 0;

        DOTween.To(
          () => _currentValue,
          x =>
          {
              _currentValue = (float)Math.Round(x, unit);
              diamondCnt.text = _currentValue.ToString();
          },
          targetDiamond, // Ŀ��ֵ
          1f // ʱ��
        ).SetTarget(diamondTrans)
        .OnComplete(() =>
        {
            diamondCnt.text = GameManager.Instance.playerInfo.Diamond.ToString();
        });
    }

    public void OnEventTriggered(GameEvent eventType, object data = null)
    {
        GameManager.Instance.UpdateAppATTToDiamond(goldIcon);
    }
}
