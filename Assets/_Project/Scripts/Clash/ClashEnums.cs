using UnityEngine;

namespace Project.Clash
{
    public enum ClashTeam
    {
        Blue,
        Red
    }

    public enum ClashCardType
    {
        Giant,
        Knight,
        Swarm,
        Fireball,
        Archer,
        Charger,
        RollingLog,
        RageZone
    }

    public struct ClashCardInfo
    {
        public ClashCardType type;
        public string displayName;
        public int cost;
        public Color accentColor;

        public ClashCardInfo(ClashCardType t, string name, int elixirCost, Color color)
        {
            type = t;
            displayName = name;
            cost = elixirCost;
            accentColor = color;
        }
    }
}
