using System.Collections.Generic;
using UnityEngine;

// =====================================================================================
//  Zo_MarketSystem
//
//  Fish prices. This is everything the player CAN see: prices, demand and trends.
//  It never says how many fish are left in the water. Selling a lot of one fish
//  pushes its price down, so the player feels supply without being shown it.
//
//  How a price is worked out:
//      price = base price  x  demand  x  supply factor  x  maturity factor
//
//    - base price      : from SpeciesDef in Zo_GameData
//    - demand          : 0.55 to 1.75, drifts randomly each day
//    - supply factor   : below 1 after the player sells a lot, recovers over a few days
//    - maturity factor : young fish are worth less (38% of the price at size 0)
//
//  To use it: add the Zo_MarketSystem component to any GameObject. That's it.
// =====================================================================================

namespace BigFish
{
    /// <summary>One fish sitting in the player's hold.</summary>
    public struct CaughtFish
    {
        public Species Species;

        /// <summary>How grown up the fish is, from 0 (tiny) to 1 (full size).</summary>
        public float Maturity;

        /// <summary>Length in centimetres.</summary>
        public float Cm;

        /// <summary>Which region it was caught in (index into RegionDef.All).</summary>
        public int RegionIndex;

        public bool FullyGrown => Maturity >= 0.8f;
    }

    /// <summary>
    /// Put this on one GameObject in the scene. It sets itself up in Awake, updates
    /// prices every frame and starts a new market day on its own.
    /// </summary>
    [AddComponentMenu("Big Fish/Zo Market System")]
    public class Zo_MarketSystem : MonoBehaviour
    {
        [Tooltip("Turn off to freeze prices (e.g. in menus).")]
        public bool simulate = true;

        [Tooltip("Read only: how many in-game days have passed.")]
        public int currentDay;

        // Real seconds since the current day started.
        private float _secondsIntoDay;

        /// <summary>How many days of price history to remember for the trend charts.</summary>
        public const int HistoryDays = 7;

        // Tuning numbers
        private const float SupplyPricePenalty = 0.016f;   // how much each fish of glut lowers the price
        private const float MinDemand = 0.55f;
        private const float MaxDemand = 1.75f;
        private const float DailyDemandSwing = 0.26f;      // the most demand can change in one day
        private const float YoungFishValue = 0.38f;        // price fraction for a fish of maturity 0

        // Every array below has one entry per species, indexed by (int)Species.
        private float[] _demand;          // current demand (moves smoothly toward the target)
        private float[] _demandTarget;    // where demand is heading today
        private float[] _supplyGlut;      // goes up for every fish sold, then drains back to 0
        private int[] _soldToday;         // fish sold today (reset each new day)
        private List<float>[] _priceHistory;

        /// <summary>Total money the player has ever made from selling fish.</summary>
        public int LifetimeRevenue;

        /// <summary>Total fish the player has ever sold.</summary>
        public int LifetimeFishSold;

        /// <summary>Every species the player has caught at least once.</summary>
        public readonly HashSet<Species> SpeciesCaught = new HashSet<Species>();

        // ---------------------------------------------------------------- Unity

        void Awake()
        {
            Init();
        }

        void Update()
        {
            if (!simulate)
                return;

            Tick(Time.deltaTime);

            // Start a new market day each time a full day has passed.
            _secondsIntoDay += Time.deltaTime;
            if (_secondsIntoDay >= Balance.DayLengthSeconds)
            {
                _secondsIntoDay -= Balance.DayLengthSeconds;
                currentDay++;
                OnNewDay();
            }
        }

        // ---------------------------------------------------------------- setup

        /// <summary>
        /// Sets up starting demand and a week of fake price history. Runs automatically in Awake.
        /// Call it again to reset the market.
        /// </summary>
        public void Init()
        {
            currentDay = 0;
            _secondsIntoDay = 0f;

            int speciesCount = SpeciesDef.Count;

            _demand = new float[speciesCount];
            _demandTarget = new float[speciesCount];
            _supplyGlut = new float[speciesCount];
            _soldToday = new int[speciesCount];
            _priceHistory = new List<float>[speciesCount];

            // Start demand near normal (0.85 to 1.15).
            for (int i = 0; i < speciesCount; i++)
            {
                _demand[i] = Random.Range(0.85f, 1.15f);
                _demandTarget[i] = _demand[i];
                _priceHistory[i] = new List<float>();
            }

            // Fill a week of history close to today's price, so the opening trend looks about flat.
            // (This has to come after demand is set, because the price depends on demand.)
            for (int i = 0; i < speciesCount; i++)
            {
                float todaysPrice = ListedPrice((Species)i);

                for (int day = 0; day < HistoryDays; day++)
                    _priceHistory[i].Add(todaysPrice * Random.Range(0.90f, 1.10f));
            }
        }

        // ---------------------------------------------------------------- every frame / every day

        /// <summary>Moves demand and supply along. Update calls this every frame.</summary>
        public void Tick(float deltaSeconds)
        {
            float days = deltaSeconds / Balance.DayLengthSeconds;

            for (int i = 0; i < _demand.Length; i++)
            {
                // Demand eases toward today's target instead of jumping.
                float blend = 1f - Mathf.Exp(-days * 3.2f);
                _demand[i] = Mathf.Lerp(_demand[i], _demandTarget[i], blend);

                // A glut clears over a few days as the market absorbs the fish.
                float drain = _supplyGlut[i] * days * 1.6f + days * 2f;
                _supplyGlut[i] = Mathf.Max(0f, _supplyGlut[i] - drain);
            }
        }

        /// <summary>Starts a new market day. Update calls this automatically once per in-game day.</summary>
        public void OnNewDay()
        {
            for (int i = 0; i < _demand.Length; i++)
            {
                // Pick a new demand target for today.
                float change = Random.Range(-DailyDemandSwing, DailyDemandSwing);
                _demandTarget[i] = Mathf.Clamp(_demandTarget[i] + change, MinDemand, MaxDemand);

                // Record today's price and forget anything older than a week.
                List<float> history = _priceHistory[i];
                history.Add(ListedPrice((Species)i));
                while (history.Count > HistoryDays)
                    history.RemoveAt(0);

                _soldToday[i] = 0;
            }
        }

        // ---------------------------------------------------------------- prices

        /// <summary>Current demand for a species (0.55 to 1.75, where 1 is normal).</summary>
        public float Demand(Species species)
        {
            return _demand[(int)species];
        }

        /// <summary>1 = normal. Drops below 1 when the player has sold a lot of this species recently.</summary>
        public float SupplyFactor(Species species)
        {
            return SupplyFactorFor(_supplyGlut[(int)species]);
        }

        /// <summary>What the market pays for one fish of this species and size.</summary>
        public int UnitPrice(Species species, float maturity = 1f)
        {
            int i = (int)species;
            return PriceFor(species, _demand[i], _supplyGlut[i], maturity);
        }

        /// <summary>The headline price shown on the market board (for a fully grown fish).</summary>
        public int ListedPrice(Species species)
        {
            return UnitPrice(species, 1f);
        }

        /// <summary>How much the price has changed over the last week, in percent. +10 means up 10%.</summary>
        public float TrendPercent(Species species)
        {
            List<float> history = _priceHistory[(int)species];
            if (history.Count < 2)
                return 0f;

            float oldestPrice = history[0];
            float currentPrice = ListedPrice(species);

            if (oldestPrice <= 0.01f)
                return 0f;

            return (currentPrice - oldestPrice) / oldestPrice * 100f;
        }

        /// <summary>The last week of prices for a species, oldest first. Use it for charts.</summary>
        public IReadOnlyList<float> History(Species species)
        {
            return _priceHistory[(int)species];
        }

        // ---------------------------------------------------------------- selling

        /// <summary>Sells every fish in the hold. Returns the money earned.</summary>
        public int Sell(IList<CaughtFish> hold)
        {
            int totalEarned = 0;

            foreach (CaughtFish fish in hold)
            {
                int i = (int)fish.Species;

                totalEarned += UnitPrice(fish.Species, fish.Maturity);

                // Each fish sold floods the market a little, so the next one sells for less.
                _supplyGlut[i] += 1f;
                _soldToday[i]++;
                LifetimeFishSold++;
            }

            LifetimeRevenue += totalEarned;
            return totalEarned;
        }

        /// <summary>
        /// Shows what selling the hold WOULD earn, without selling anything.
        /// Includes the price drop the sale itself would cause, so it matches Sell().
        /// </summary>
        public int Quote(IList<CaughtFish> hold)
        {
            int total = 0;

            // Pretend glut from the fish counted so far in this quote.
            float[] pretendGlut = new float[SpeciesDef.Count];

            foreach (CaughtFish fish in hold)
            {
                int i = (int)fish.Species;
                float glut = _supplyGlut[i] + pretendGlut[i];

                total += PriceFor(fish.Species, _demand[i], glut, fish.Maturity);
                pretendGlut[i] += 1f;
            }
            return total;
        }

        // ---------------------------------------------------------------- advisor

        /// <summary>The species with the best mix of high demand and low glut right now.</summary>
        public Species HottestSpecies()
        {
            int bestIndex = 0;
            float bestScore = -1f;

            for (int i = 0; i < _demand.Length; i++)
            {
                float score = _demand[i] * SupplyFactor((Species)i);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                }
            }
            return (Species)bestIndex;
        }

        /// <summary>
        /// What the financial advisor says. He only ever looks at prices, so he will
        /// happily push a species that has three fish left in the sea.
        /// </summary>
        public string AdvisorLine()
        {
            Species hottest = HottestSpecies();
            string name = SpeciesDef.Get(hottest).Name;
            float trend = TrendPercent(hottest);

            if (trend > 12f)
                return $"{name} is up {trend:0}% this week. Whatever you can land, I can move.";

            if (trend < -12f)
                return $"{name} is still our best margin even off {Mathf.Abs(trend):0}%. Volume fixes that.";

            return $"{name} is holding at ${ListedPrice(hottest):n0}. Steady money if you keep the volume up.";
        }

        // ---------------------------------------------------------------- price maths

        /// <summary>The price formula from the top of the file. Always at least $1.</summary>
        private static int PriceFor(Species species, float demand, float glut, float maturity)
        {
            float basePrice = SpeciesDef.Get(species).BasePrice;
            float maturityFactor = YoungFishValue + (1f - YoungFishValue) * maturity;

            float price = basePrice * demand * SupplyFactorFor(glut) * maturityFactor;
            return Mathf.Max(1, Mathf.RoundToInt(price));
        }

        /// <summary>Turns a glut amount into a price multiplier. 0 glut = 1 (full price).</summary>
        private static float SupplyFactorFor(float glut)
        {
            return 1f / (1f + glut * SupplyPricePenalty);
        }
    }
}
