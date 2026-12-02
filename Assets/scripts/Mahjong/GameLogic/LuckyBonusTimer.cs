using MahjongGame.Model;

namespace MahjongGame.GameLogic
{
    internal sealed class LuckyBonusTimer
    {
        private double? popupDueAt;
        private double? operationReadyAt;
        private double? adStartedAt;
        private bool eligibleLevel;
        private bool popupOpen;

        public void EnterLevel(int playerLevel, double now)
        {
            eligibleLevel = playerLevel >= MahjongConfig.LuckyBonusMinLevel;
            operationReadyAt = null;
            if (eligibleLevel)
            {
                popupDueAt ??= (adStartedAt ?? now) + MahjongConfig.LuckyBonusFirstDelaySeconds;
            }
        }

        public void RegisterOperation(double now)
        {
            if (eligibleLevel && !popupOpen && !adStartedAt.HasValue)
            {
                operationReadyAt ??= now + MahjongConfig.LuckyBonusOperationDelaySeconds;
            }
        }

        public bool CanOpenPopup(double now)
        {
            return eligibleLevel && !popupOpen && !adStartedAt.HasValue &&
                   popupDueAt.HasValue && now >= popupDueAt.Value &&
                   operationReadyAt.HasValue && now >= operationReadyAt.Value;
        }

        public void OpenPopup()
        {
            popupOpen = true;
        }

        public void ClosePopup(double now)
        {
            if (!popupOpen)
            {
                return;
            }

            popupOpen = false;
            operationReadyAt = null;
            popupDueAt = (adStartedAt ?? now) + MahjongConfig.LuckyBonusRepeatDelaySeconds;
        }

        public void BeginAd(double now)
        {
            adStartedAt ??= now;
        }

        public void EndAd(double now, bool wasDisplayed)
        {
            if (!adStartedAt.HasValue)
            {
                return;
            }

            double pausedAt = adStartedAt.Value;
            adStartedAt = null;
            if (!popupDueAt.HasValue)
            {
                return;
            }

            if (wasDisplayed && !popupOpen && pausedAt >= popupDueAt.Value)
            {
                operationReadyAt = null;
            }

            popupDueAt += now - pausedAt;
        }
    }
}
