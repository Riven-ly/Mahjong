using System;
using System.Collections.Generic;
using MahjongGame.GameLogic;
using MahjongGame.Model;
using Newtonsoft.Json;
using UnityEngine;

namespace MahjongGame.View
{
    /// <summary>
    /// 从 Resources 加载并查询麻将关卡目录。
    /// </summary>
    public static class MahjongLevelCatalogLoader
    {
        private const int ExcludedFallbackLevelCount = 10; // 兜底选关时排除的前置关卡数量
        private const string OpeningLevelResourcePath = "Mahjong/OpeningLevels";
        private const int FirstOpeningLevel = 2;
        private const int LastOpeningLevel = 40;
        private static MahjongLevelCatalog openingCatalog;
        private static MahjongLevelCatalog catalog; // 已加载的关卡目录缓存
        private static Dictionary<int, MahjongLevelDefinition> levelsById; // 关卡编号到配置的查询缓存
        private static List<MahjongLevelDefinition> fallbackLevels; // 排除简单关后的随机兜底候选关卡
        private static Dictionary<int, MahjongLevelDefinition> sessionFallbackLevels = new Dictionary<int, MahjongLevelDefinition>(); // 当前应用会话内按玩家等级缓存的随机兜底关卡

        /// <summary>
        /// 按实际玩家等级获取开局固定棋盘。首关和第 40 关之后沿用原有入口。
        /// </summary>
        public static MahjongLevelDefinition GetOpeningLevel(int playerLevel)
        {
            if (playerLevel < FirstOpeningLevel || playerLevel > LastOpeningLevel)
                return null;

            if (openingCatalog == null)
            {
                TextAsset asset = Resources.Load<TextAsset>(OpeningLevelResourcePath);
                openingCatalog = asset != null
                    ? JsonConvert.DeserializeObject<MahjongLevelCatalog>(asset.text)
                    : new MahjongLevelCatalog();
            }

            MahjongLevelDefinition source = openingCatalog.levels.Find(level => level.level == playerLevel);
            if (source == null)
            {
                Debug.LogError($"缺少开局关卡配置 {playerLevel}，将使用原有棋盘。");
                return null;
            }

            return CreateRuntimeLevel(source, openingCatalog.cardTypeIds);
        }

        /// <summary>
        /// 按玩家等级获取关卡；缺失对应等级时在当前应用会话内随机并固定一关。
        /// </summary>
        public static MahjongLevelDefinition GetLevel(int playerLevel)
        {
            EnsureLoaded();
            if (levelsById.TryGetValue(playerLevel, out MahjongLevelDefinition levelDefinition))
            {
                return CreateRuntimeLevel(levelDefinition, catalog.cardTypeIds);
            }

            if (sessionFallbackLevels.TryGetValue(playerLevel, out MahjongLevelDefinition fallbackLevel))
            {
                return CreateRuntimeLevel(fallbackLevel, catalog.cardTypeIds);
            }

            fallbackLevel = fallbackLevels[UnityEngine.Random.Range(0, fallbackLevels.Count)];
            sessionFallbackLevels.Add(playerLevel, fallbackLevel);
            Debug.LogWarning($"未找到玩家等级{playerLevel}对应关卡，当前会话随机使用关卡{fallbackLevel.level}。");
            return CreateRuntimeLevel(fallbackLevel, catalog.cardTypeIds);
        }

        /// <summary>
        /// 根据关卡配置复制固定牌型，或生成本局随机两两配对牌面。
        /// </summary>
        private static MahjongLevelDefinition CreateRuntimeLevel(MahjongLevelDefinition levelDefinition, IReadOnlyList<int> cardTypeIds)
        {
            if (levelDefinition == null)
            {
                return null;
            }

            MahjongLevelDefinition randomizedLevel = MahjongLevelRandomizer.CreateRandomizedLevel(
                levelDefinition,
                cardTypeIds,
                new System.Random(unchecked(Environment.TickCount * 31 + levelDefinition.level)));
            return randomizedLevel ?? levelDefinition;
        }

        /// <summary>
        /// 加载并缓存关卡目录。运行时直接信任编辑器已生成和校验的配置。
        /// </summary>
        private static void EnsureLoaded()
        {
            if (catalog != null)
            {
                return;
            }

            TextAsset levelAsset = Resources.Load<TextAsset>(MahjongConfig.LevelCatalogResourcePath);
            catalog = JsonConvert.DeserializeObject<MahjongLevelCatalog>(levelAsset.text);
            levelsById = new Dictionary<int, MahjongLevelDefinition>(catalog.levels.Count);
            List<MahjongLevelDefinition> sortedLevels = new List<MahjongLevelDefinition>(catalog.levels);
            sortedLevels.Sort((left, right) => left.level.CompareTo(right.level));
            for (int i = 0; i < sortedLevels.Count; i++)
            {
                MahjongLevelDefinition levelDefinition = sortedLevels[i];
                levelsById[levelDefinition.level] = levelDefinition;
            }

            int fallbackStartIndex = Mathf.Min(ExcludedFallbackLevelCount, sortedLevels.Count - 1);
            fallbackLevels = sortedLevels.GetRange(fallbackStartIndex, sortedLevels.Count - fallbackStartIndex);
        }
    }
}
