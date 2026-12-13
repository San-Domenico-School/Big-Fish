using UnityEngine;

// =====================================================================================
//  Zo_GameData
//
//  All the fixed game data used by Zo_EcosystemManager and Zo_MarketSystem:
//    - Species     : every kind of fish
//    - SpeciesDef  : the stats for each fish (price, rarity, what it eats)
//    - RegionDef   : the fishing grounds on the map and which fish live there
//    - HabitatDef  : things you can build to help fish recover
//    - BaitKind / BaitDef : bait types and which fish they attract
//    - Balance     : shared tuning numbers
//    - Zo_GameData : a component that lets you tune Balance in the Inspector
//
//  The fish match SufianS_EconomyManager and WorldStateManager (same names and prices).
//  Every other number here is a starting value. Change them freely to tune the game.
// =====================================================================================

namespace BigFish
{
    // -------------------------------------------------------------------------
    //  SPECIES
    // -------------------------------------------------------------------------

    /// <summary>
    /// Every fish in the game.
    /// IMPORTANT: this order must match the order of SpeciesDef.All below.
    /// </summary>
    public enum Species
    {
        BluefinTuna,
        Cod,
        KingCrab,
        Mackerel,
        Salmon,
        SeaBass,
        Swordfish,
    }

    /// <summary>The stats for one kind of fish.</summary>
    public class SpeciesDef
    {
        public Species Species;

        /// <summary>The text id the economy uses, e.g. "bluefin_tuna".</summary>
        public string Id;

        /// <summary>The name shown to the player.</summary>
        public string Name;

        /// <summary>Price of one fully grown fish before demand and supply change it.</summary>
        public int BasePrice;

        /// <summary>0 = common and easy to find, 1 = rare and hard to find.</summary>
        public float Difficulty;

        /// <summary>True if this fish can only be caught in a trap, not on a rod.</summary>
        public bool TrapOnly;

        /// <summary>The fish this one eats. Empty if it doesn't depend on other fish.</summary>
        public Species[] Prey;

        public SpeciesDef(Species species, string id, string name, int basePrice,
                          float difficulty, bool trapOnly, params Species[] prey)
        {
            Species = species;
            Id = id;
            Name = name;
            BasePrice = basePrice;
            Difficulty = difficulty;
            TrapOnly = trapOnly;
            Prey = prey;
        }

        /// <summary>Every species, in the same order as the Species enum.</summary>
        public static readonly SpeciesDef[] All =
        {
            //             species              id              name            price  difficulty  trapOnly  eats...
            new SpeciesDef(Species.BluefinTuna, "bluefin_tuna", "Bluefin Tuna", 90,    0.85f,      false,    Species.Mackerel),
            new SpeciesDef(Species.Cod,         "cod",          "Cod",          14,    0.25f,      false,    Species.Mackerel),
            new SpeciesDef(Species.KingCrab,    "king_crab",    "King Crab",    40,    0.50f,      true),
            new SpeciesDef(Species.Mackerel,    "mackerel",     "Mackerel",      8,    0.05f,      false),
            new SpeciesDef(Species.Salmon,      "salmon",       "Salmon",       24,    0.40f,      false),
            new SpeciesDef(Species.SeaBass,     "sea_bass",     "Sea Bass",     18,    0.30f,      false,    Species.Mackerel),
            new SpeciesDef(Species.Swordfish,   "swordfish",    "Swordfish",    55,    0.70f,      false,    Species.Mackerel, Species.Cod),
        };

        /// <summary>How many species there are.</summary>
        public static int Count => All.Length;

        /// <summary>Looks up the stats for a species.</summary>
        public static SpeciesDef Get(Species species)
        {
            return All[(int)species];
        }
    }

    // -------------------------------------------------------------------------
    //  REGIONS (fishing grounds)
    // -------------------------------------------------------------------------

    /// <summary>How one species starts out in one region.</summary>
    public class StockDef
    {
        public Species Species;

        /// <summary>The most fish of this species the region can hold.</summary>
        public float Capacity;

        /// <summary>How fast the population grows back each day.</summary>
        public float RegenPerDay;

        public StockDef(Species species, float capacity, float regenPerDay)
        {
            Species = species;
            Capacity = capacity;
            RegenPerDay = regenPerDay;
        }
    }

    /// <summary>A round fishing ground on the map.</summary>
    public class RegionDef
    {
        public string Name;

        /// <summary>Middle of the region in world space. X = world X, Y = world Z.</summary>
        public Vector2 Center;

        /// <summary>How far the region reaches from its center.</summary>
        public float Radius;

        /// <summary>Cost to buy the region. 0 means the player owns it from the start.</summary>
        public int Price;

        /// <summary>The main fish of this region. Used to check whether the region is collapsing.</summary>
        public Species Primary;

        /// <summary>Which fish live here and how many.</summary>
        public StockDef[] Stocks;

        /// <summary>Every region in the game.</summary>
        public static readonly RegionDef[] All =
        {
            new RegionDef
            {
                Name    = "Home Cove",
                Center  = new Vector2(0f, 0f),
                Radius  = 120f,
                Price   = 0,
                Primary = Species.Mackerel,
                Stocks  = new[]
                {
                    //           species           capacity  regen/day
                    new StockDef(Species.Mackerel, 400f,     0.35f),
                    new StockDef(Species.Cod,      160f,     0.20f),
                    new StockDef(Species.SeaBass,  120f,     0.18f),
                    new StockDef(Species.KingCrab,  60f,     0.10f),
                },
            },
            new RegionDef
            {
                Name    = "Outer Reef",
                Center  = new Vector2(250f, 0f),
                Radius  = 110f,
                Price   = 2500,
                Primary = Species.Salmon,
                Stocks  = new[]
                {
                    new StockDef(Species.Mackerel, 300f,     0.35f),
                    new StockDef(Species.Salmon,   150f,     0.16f),
                    new StockDef(Species.SeaBass,  100f,     0.18f),
                },
            },
            new RegionDef
            {
                Name    = "Deep Water",
                Center  = new Vector2(0f, 300f),
                Radius  = 140f,
                Price   = 8000,
                Primary = Species.BluefinTuna,
                Stocks  = new[]
                {
                    new StockDef(Species.Mackerel,    350f,  0.35f),
                    new StockDef(Species.BluefinTuna,  40f,  0.06f),
                    new StockDef(Species.Swordfish,    50f,  0.08f),
                },
            },
        };

        /// <summary>How many regions there are.</summary>
        public static int Count => All.Length;
    }

    // -------------------------------------------------------------------------
    //  HABITATS (things you can build to help fish recover)
    // -------------------------------------------------------------------------

    public class HabitatDef
    {
        public string Name;
        public int Price;

        /// <summary>The species this habitat helps.</summary>
        public Species[] Helps;

        /// <summary>Multiplies how many fish the region can hold. 1.25 = 25% more.</summary>
        public float CapacityMul = 1f;

        /// <summary>Multiplies how fast fish grow back. 1.2 = 20% faster.</summary>
        public float RegenMul = 1f;

        public static readonly HabitatDef[] All =
        {
            new HabitatDef
            {
                Name        = "Kelp Bed",
                Price       = 600,
                Helps       = new[] { Species.Mackerel, Species.SeaBass, Species.Cod },
                CapacityMul = 1.25f,
                RegenMul    = 1.20f,
            },
            new HabitatDef
            {
                Name        = "Artificial Reef",
                Price       = 1500,
                Helps       = new[] { Species.KingCrab, Species.Cod },
                CapacityMul = 1.40f,
                RegenMul    = 1.15f,
            },
            new HabitatDef
            {
                Name        = "Spawning Run",
                Price       = 2200,
                Helps       = new[] { Species.Salmon },
                CapacityMul = 1.30f,
                RegenMul    = 1.35f,
            },
        };
    }

    // -------------------------------------------------------------------------
    //  BAIT
    // -------------------------------------------------------------------------

    /// <summary>
    /// Every bait type.
    /// IMPORTANT: this order must match the order of BaitDef.All below.
    /// </summary>
    public enum BaitKind
    {
        None,
        Worms,
        Squid,
        LiveBait,
    }

    public class BaitDef
    {
        public BaitKind Kind;
        public string Name;
        public int Price;

        /// <summary>The species this bait attracts.</summary>
        public Species[] Favours;

        /// <summary>How much more likely a favoured fish is to bite. 2 = twice as likely.</summary>
        public float Pull = 1f;

        public static readonly BaitDef[] All =
        {
            new BaitDef
            {
                Kind    = BaitKind.None,
                Name    = "No Bait",
                Price   = 0,
                Favours = new Species[0],
                Pull    = 1f,
            },
            new BaitDef
            {
                Kind    = BaitKind.Worms,
                Name    = "Worms",
                Price   = 5,
                Favours = new[] { Species.Mackerel, Species.Cod, Species.SeaBass },
                Pull    = 1.8f,
            },
            new BaitDef
            {
                Kind    = BaitKind.Squid,
                Name    = "Squid",
                Price   = 15,
                Favours = new[] { Species.Salmon, Species.Swordfish },
                Pull    = 2.2f,
            },
            new BaitDef
            {
                Kind    = BaitKind.LiveBait,
                Name    = "Live Bait",
                Price   = 30,
                Favours = new[] { Species.BluefinTuna, Species.Swordfish },
                Pull    = 2.6f,
            },
        };

        /// <summary>Looks up the stats for a bait type.</summary>
        public static BaitDef Get(BaitKind kind)
        {
            return All[(int)kind];
        }
    }

    // -------------------------------------------------------------------------
    //  BALANCE (shared tuning numbers)
    //  These are the defaults. A Zo_GameData component in the scene overrides them.
    // -------------------------------------------------------------------------

    public static class Balance
    {
        /// <summary>Real seconds in one in-game day (300 = 5 minutes).</summary>
        public static float DayLengthSeconds = 300f;

        /// <summary>A stock below this fullness (20%) counts as "crashed".</summary>
        public static float CrashThreshold = 0.2f;

        /// <summary>How much resilience a stock loses each time it crashes.</summary>
        public static float RegenDegradeStep = 0.15f;

        /// <summary>A stock below this fullness (3%) can go extinct...</summary>
        public static float ExtinctThreshold = 0.03f;

        /// <summary>...but only if its resilience has also dropped below this.</summary>
        public static float ExtinctResilience = 0.35f;
    }

    // -------------------------------------------------------------------------
    //  COMPONENT: tune the balance numbers from the Inspector
    // -------------------------------------------------------------------------

    /// <summary>
    /// Put this on any GameObject to tune the Balance numbers in the Inspector.
    /// Changes made during Play mode take effect immediately.
    /// Without this component, the defaults in Balance are used.
    /// </summary>
    [AddComponentMenu("Big Fish/Zo Game Data")]
    public class Zo_GameData : MonoBehaviour
    {
        [Header("Time")]
        [Tooltip("Real seconds in one in-game day (300 = 5 minutes).")]
        [Min(1f)] public float dayLengthSeconds = 300f;

        [Header("Fish Populations")]
        [Tooltip("A stock below this fullness counts as crashed (0.2 = 20%).")]
        [Range(0f, 1f)] public float crashThreshold = 0.2f;

        [Tooltip("How much resilience a stock loses each time it crashes.")]
        [Range(0f, 1f)] public float regenDegradeStep = 0.15f;

        [Tooltip("A stock below this fullness can go extinct (0.03 = 3%)...")]
        [Range(0f, 1f)] public float extinctThreshold = 0.03f;

        [Tooltip("...but only if its resilience has also dropped below this.")]
        [Range(0f, 1f)] public float extinctResilience = 0.35f;

        // Runs before any Start(), so the numbers are set before the game uses them.
        void Awake()
        {
            ApplyToBalance();
        }

        // Runs whenever a value is changed in the Inspector.
        void OnValidate()
        {
            ApplyToBalance();
        }

        /// <summary>Copies the Inspector values into Balance, where the other scripts read them.</summary>
        public void ApplyToBalance()
        {
            Balance.DayLengthSeconds = dayLengthSeconds;
            Balance.CrashThreshold = crashThreshold;
            Balance.RegenDegradeStep = regenDegradeStep;
            Balance.ExtinctThreshold = extinctThreshold;
            Balance.ExtinctResilience = extinctResilience;
        }
    }
}
