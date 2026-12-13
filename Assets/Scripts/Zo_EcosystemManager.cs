using System.Collections.Generic;
using UnityEngine;

// =====================================================================================
//  Zo_EcosystemManager
//
//  Simulates the fish actually living in the water. The player never sees these
//  numbers directly; they're supposed to read the health of the water instead.
//
//  The file has three parts:
//    - Stock               : one species' population in one region
//    - RegionState         : one fishing ground and all the stocks in it
//    - Zo_EcosystemManager : the component that runs everything
//
//  To use it: add the Zo_EcosystemManager component to any GameObject. That's it.
//
//  The data it starts from (species, regions, habitats, bait) is in Zo_GameData.
// =====================================================================================

namespace BigFish
{
    // -------------------------------------------------------------------------
    //  STOCK: one species' population inside one region
    // -------------------------------------------------------------------------

    public class Stock
    {
        public Species Species;

        /// <summary>How many fish are alive right now.</summary>
        public float Population;

        /// <summary>How many fish the region could hold before habitats and pollution.</summary>
        public float BaseCapacity;

        /// <summary>How fast the population grows back each day.</summary>
        public float RegenPerDay;

        /// <summary>How many fish there were at the start of the game.</summary>
        public float StartPopulation;

        /// <summary>
        /// 1 = healthy. Drops every time the stock crashes and never comes back,
        /// so overfishing does lasting damage.
        /// </summary>
        public float Resilience = 1f;

        /// <summary>True once this species is gone from the region for good.</summary>
        public bool Extinct;

        /// <summary>Bonuses from habitats built in the region (1 = no bonus).</summary>
        public float HabitatCapacityMul = 1f;
        public float HabitatRegenMul = 1f;

        // Stops one crash from being counted every frame. It resets once the stock recovers.
        private bool _alreadyCountedThisCrash;

        /// <summary>How many fish the region can hold right now, after habitats, food and pollution.</summary>
        public float EffectiveCapacity(float pollution, float preyFactor)
        {
            float pollutionPenalty = 1f - pollution * 0.45f;
            return BaseCapacity * HabitatCapacityMul * preyFactor * pollutionPenalty;
        }

        /// <summary>How full the stock is, from 0 (empty) to 1 (full).</summary>
        public float Fill(float pollution, float preyFactor)
        {
            float capacity = EffectiveCapacity(pollution, preyFactor);
            if (capacity <= 0.01f)
                return 0f;

            return Mathf.Clamp01(Population / capacity);
        }

        /// <summary>Moves the population forward in time by the given number of in-game days.</summary>
        public void Step(float days, float pollution, float preyFactor)
        {
            if (Extinct)
            {
                Population = 0f;
                return;
            }

            float capacity = EffectiveCapacity(pollution, preyFactor);
            if (capacity < 1f)
                capacity = 1f;

            // 1) Grow the population.
            //    Logistic growth: fast when the stock is half full, slow when it's nearly
            //    empty or nearly full. A small trickle of fish also swims in from outside,
            //    so a region you leave alone really does recover (unless it's too damaged).
            float growthRate = RegenPerDay * HabitatRegenMul * Resilience * (1f - pollution * 0.6f);
            float births = Population * growthRate * (1f - Population / capacity);
            float newArrivals = capacity * 0.005f * Resilience * (1f - pollution);

            Population += (births + newArrivals) * days;
            Population = Mathf.Clamp(Population, 0f, capacity);

            float fill = Population / capacity;

            // 2) Did the stock just crash? Each crash permanently lowers its resilience.
            if (fill < Balance.CrashThreshold && !_alreadyCountedThisCrash)
            {
                _alreadyCountedThisCrash = true;
                Resilience = Mathf.Max(0.08f, Resilience - Balance.RegenDegradeStep);
            }
            else if (fill > 0.45f)
            {
                // Recovered enough that the next crash counts as a new one.
                _alreadyCountedThisCrash = false;
            }

            // 3) Nearly empty AND badly damaged = gone for good.
            if (fill < Balance.ExtinctThreshold && Resilience < Balance.ExtinctResilience)
            {
                Extinct = true;
                Population = 0f;
            }
        }
    }

    // -------------------------------------------------------------------------
    //  REGION STATE: one fishing ground while the game is running
    // -------------------------------------------------------------------------

    public class RegionState
    {
        /// <summary>The fixed data for this region (name, position, price...).</summary>
        public RegionDef Def;

        /// <summary>True if the player owns this region.</summary>
        public bool Owned;

        /// <summary>Every species living here.</summary>
        public Stock[] Stocks;

        /// <summary>0 to 1. Comes from corporate development and never goes back down.</summary>
        public float Pollution;

        /// <summary>Habitats the player has built here.</summary>
        public readonly List<HabitatDef> Habitats = new List<HabitatDef>();

        /// <summary>Total fish in the region at the start of the game.</summary>
        public float StartTotal;

        /// <summary>Finds the stock for a species, or null if it doesn't live here.</summary>
        public Stock Find(Species species)
        {
            foreach (Stock stock in Stocks)
            {
                if (stock.Species == species)
                    return stock;
            }
            return null;
        }

        /// <summary>Total fish of every species in the region.</summary>
        public float TotalPopulation
        {
            get
            {
                float total = 0f;
                foreach (Stock stock in Stocks)
                    total += stock.Population;
                return total;
            }
        }

        /// <summary>
        /// Overall health from 0 to 1: the average fullness of every stock, lowered by pollution.
        /// Use it for water colour, how many fish shadows to show, and whether fishing works.
        /// </summary>
        public float Health
        {
            get
            {
                if (Stocks.Length == 0)
                    return 0f;

                float fullnessSum = 0f;
                foreach (Stock stock in Stocks)
                {
                    float capacity = stock.BaseCapacity * stock.HabitatCapacityMul;
                    if (capacity > 0.01f)
                        fullnessSum += Mathf.Clamp01(stock.Population / capacity);
                }

                float averageFullness = fullnessSum / Stocks.Length;
                float pollutionPenalty = 1f - Pollution * 0.5f;
                return Mathf.Clamp01(averageFullness * pollutionPenalty);
            }
        }

        /// <summary>Fish now compared to the start. 1 = same as the start, 0.5 = half.</summary>
        public float PopulationFraction
        {
            get
            {
                if (StartTotal <= 0.01f)
                    return 0f;
                return TotalPopulation / StartTotal;
            }
        }

        /// <summary>
        /// Same as PopulationFraction, but for the region's main fish only.
        /// This is what the early-exit check watches.
        /// </summary>
        public float PrimaryFraction
        {
            get
            {
                Stock primary = Find(Def.Primary);

                if (primary == null)
                    return PopulationFraction;
                if (primary.Extinct)
                    return 0f;
                if (primary.StartPopulation <= 0.01f)
                    return 0f;

                return primary.Population / primary.StartPopulation;
            }
        }

        /// <summary>True when every species here is extinct or has 3 or fewer fish left.</summary>
        public bool Dead
        {
            get
            {
                foreach (Stock stock in Stocks)
                {
                    bool stillAlive = !stock.Extinct && stock.Population > 3f;
                    if (stillAlive)
                        return false;
                }
                return true;
            }
        }

        /// <summary>True if a world position is inside this region (height is ignored).</summary>
        public bool Contains(Vector3 worldPosition)
        {
            Vector2 flatPosition = new Vector2(worldPosition.x, worldPosition.z);
            return Vector2.Distance(flatPosition, Def.Center) <= Def.Radius;
        }
    }

    // -------------------------------------------------------------------------
    //  ECOSYSTEM MANAGER: the component that runs the simulation
    // -------------------------------------------------------------------------

    /// <summary>
    /// Put this on one GameObject in the scene. It sets itself up in Awake and
    /// runs the simulation every frame, so nothing else needs to call it.
    /// </summary>
    [AddComponentMenu("Big Fish/Zo Ecosystem Manager")]
    public class Zo_EcosystemManager : MonoBehaviour
    {
        [Tooltip("Turn off to pause the fish simulation (e.g. in menus).")]
        public bool simulate = true;

        /// <summary>Every region, in the same order as RegionDef.All.</summary>
        public RegionState[] Regions;

        // ---------------------------------------------------------------- Unity

        void Awake()
        {
            Init();
        }

        void Update()
        {
            if (simulate)
                Tick(Time.deltaTime);
        }

        // ---------------------------------------------------------------- setup

        /// <summary>
        /// Builds every region and fills it with fish. Runs automatically in Awake.
        /// Call it again to reset every region to the start.
        /// </summary>
        public void Init()
        {
            Regions = new RegionState[RegionDef.Count];

            for (int r = 0; r < RegionDef.Count; r++)
            {
                RegionDef regionDef = RegionDef.All[r];

                var region = new RegionState
                {
                    Def = regionDef,
                    Owned = regionDef.Price == 0,   // free regions start owned
                    Stocks = new Stock[regionDef.Stocks.Length],
                };

                for (int s = 0; s < regionDef.Stocks.Length; s++)
                {
                    StockDef stockDef = regionDef.Stocks[s];

                    // Start each stock at 92% full.
                    float startingFish = stockDef.Capacity * 0.92f;

                    region.Stocks[s] = new Stock
                    {
                        Species = stockDef.Species,
                        BaseCapacity = stockDef.Capacity,
                        RegenPerDay = stockDef.RegenPerDay,
                        Population = startingFish,
                        StartPopulation = startingFish,
                    };
                }

                region.StartTotal = region.TotalPopulation;
                Regions[r] = region;
            }
        }

        // ---------------------------------------------------------------- every frame

        /// <summary>Moves every stock forward in time. Update calls this every frame.</summary>
        public void Tick(float deltaSeconds)
        {
            float days = deltaSeconds / Balance.DayLengthSeconds;

            foreach (RegionState region in Regions)
            {
                foreach (Stock stock in region.Stocks)
                {
                    float preyFactor = PreyFactor(region, stock.Species);
                    stock.Step(days, region.Pollution, preyFactor);
                }
            }
        }

        // ---------------------------------------------------------------- lookups

        /// <summary>Which region a world position is in. If regions overlap, the closest center wins. Null if none.</summary>
        public RegionState RegionAt(Vector3 worldPosition)
        {
            Vector2 flatPosition = new Vector2(worldPosition.x, worldPosition.z);

            RegionState closestRegion = null;
            float closestDistance = float.MaxValue;

            foreach (RegionState region in Regions)
            {
                float distance = Vector2.Distance(flatPosition, region.Def.Center);
                bool inside = distance <= region.Def.Radius;

                if (inside && distance < closestDistance)
                {
                    closestDistance = distance;
                    closestRegion = region;
                }
            }

            return closestRegion;
        }

        /// <summary>
        /// How well fed a species is in a region, based on how much of its prey is left.
        /// Returns 1 if it eats nothing or its prey doesn't live here.
        /// Never goes below 0.22, so running out of prey hurts but doesn't wipe a predator out alone.
        /// </summary>
        public float PreyFactor(RegionState region, Species species)
        {
            Species[] prey = SpeciesDef.Get(species).Prey;
            if (prey == null || prey.Length == 0)
                return 1f;

            float fullnessSum = 0f;
            int preyFound = 0;

            foreach (Species preySpecies in prey)
            {
                Stock preyStock = region.Find(preySpecies);
                if (preyStock == null)
                    continue;

                float capacity = preyStock.BaseCapacity * preyStock.HabitatCapacityMul;
                if (capacity > 0.01f)
                    fullnessSum += Mathf.Clamp01(preyStock.Population / capacity);

                preyFound++;
            }

            if (preyFound == 0)
                return 1f;

            float averagePreyFullness = fullnessSum / preyFound;
            return Mathf.Lerp(0.22f, 1f, averagePreyFullness);
        }

        // ---------------------------------------------------------------- fishing

        /// <summary>
        /// Decides what bites, if anything. Fish are picked at random, weighted by how many
        /// are left, how rare they are, and whether the bait suits them.
        /// </summary>
        /// <param name="pickedSpecies">The fish that bit.</param>
        /// <param name="maturity">How grown up the fish is, from 0 (tiny) to 1 (full size).</param>
        /// <returns>True if something bit, false if nothing did.</returns>
        public bool RollBite(RegionState region, BaitKind bait, out Species pickedSpecies, out float maturity)
        {
            pickedSpecies = Species.Mackerel;
            maturity = 0f;

            if (region == null)
                return false;

            BaitDef baitDef = BaitDef.Get(bait);

            // 1) Give each stock a "bite chance" weight.
            float[] weights = new float[region.Stocks.Length];
            float totalWeight = 0f;

            for (int i = 0; i < region.Stocks.Length; i++)
            {
                Stock stock = region.Stocks[i];
                SpeciesDef speciesDef = SpeciesDef.Get(stock.Species);

                if (speciesDef.TrapOnly || stock.Extinct || stock.Population < 2f)
                    continue;   // weight stays 0, so it can't bite

                float preyFactor = PreyFactor(region, stock.Species);
                float fill = stock.Fill(region.Pollution, preyFactor);

                // A fuller stock bites more. Rare fish are harder to find even when the stock is full.
                float weight = fill * Mathf.Lerp(1f, 0.18f, speciesDef.Difficulty);

                bool baitFavoursThisFish = System.Array.IndexOf(baitDef.Favours, stock.Species) >= 0;
                if (baitFavoursThisFish)
                    weight *= baitDef.Pull;   // the right bait pulls them in
                else if (bait != BaitKind.None)
                    weight *= 0.35f;          // the wrong bait puts them off

                weights[i] = weight;
                totalWeight += weight;
            }

            // An empty or poisoned region just doesn't bite.
            if (totalWeight < 0.02f)
                return false;

            // 2) Pick one stock at random, using the weights.
            int chosenIndex = PickWeightedIndex(weights, totalWeight);
            if (chosenIndex < 0)
                return false;

            Stock chosenStock = region.Stocks[chosenIndex];
            pickedSpecies = chosenStock.Species;

            // 3) Decide how big the fish is.
            //    Overfished water is full of young fish, so catches shrink (and sell for less)
            //    well before the stock actually runs out.
            float chosenFill = chosenStock.Fill(region.Pollution, PreyFactor(region, pickedSpecies));
            float sizeCurve = Mathf.Lerp(2.8f, 0.72f, chosenFill);   // emptier water = smaller fish
            float randomSize = Mathf.Pow(Random.value, sizeCurve);
            maturity = Mathf.Clamp01(randomSize * 0.94f + 0.06f);

            return true;
        }

        /// <summary>Picks an index at random. A bigger weight means more likely. Returns -1 if nothing was picked.</summary>
        private static int PickWeightedIndex(float[] weights, float totalWeight)
        {
            float roll = Random.value * totalWeight;

            for (int i = 0; i < weights.Length; i++)
            {
                roll -= weights[i];
                if (roll <= 0f && weights[i] > 0f)
                    return i;
            }
            return -1;
        }

        /// <summary>Removes caught fish from a region's population.</summary>
        public void Harvest(RegionState region, Species species, float amount = 1f)
        {
            Stock stock = region?.Find(species);
            if (stock == null)
                return;

            stock.Population = Mathf.Max(0f, stock.Population - amount);
        }

        // ---------------------------------------------------------------- player actions

        /// <summary>Builds a habitat in a region and applies its bonuses to the species it helps.</summary>
        public void ApplyHabitat(RegionState region, HabitatDef habitat)
        {
            region.Habitats.Add(habitat);

            foreach (Species helpedSpecies in habitat.Helps)
            {
                Stock stock = region.Find(helpedSpecies);
                if (stock == null)
                    continue;

                stock.HabitatCapacityMul *= habitat.CapacityMul;
                stock.HabitatRegenMul *= habitat.RegenMul;
            }
        }

        /// <summary>
        /// Adds permanent pollution to a region (e.g. from corporate development).
        /// It also lowers how well every stock there can recover.
        /// </summary>
        public void Pollute(RegionState region, float amount)
        {
            region.Pollution = Mathf.Clamp01(region.Pollution + amount);

            foreach (Stock stock in region.Stocks)
                stock.Resilience = Mathf.Max(0.08f, stock.Resilience - amount * 0.5f);
        }

        // ---------------------------------------------------------------- scoring

        /// <summary>
        /// How healthy the player's owned water is, from 0 to 1.
        /// Mostly based on their WORST region, so wrecking one region and buying a fresh
        /// one doesn't hide the damage. Every extinct species costs a further 0.08.
        /// </summary>
        public float OwnedEcologyScore()
        {
            float fractionSum = 0f;
            float worstFraction = 1f;
            int ownedCount = 0;

            foreach (RegionState region in Regions)
            {
                if (!region.Owned)
                    continue;

                float fraction = Mathf.Clamp01(region.PopulationFraction);
                fractionSum += fraction;
                worstFraction = Mathf.Min(worstFraction, fraction);
                ownedCount++;
            }

            if (ownedCount == 0)
                return 1f;

            float averageFraction = fractionSum / ownedCount;
            float score = averageFraction * 0.35f
                        + worstFraction * 0.65f
                        - ExtinctCount() * 0.08f;

            return Mathf.Clamp01(score);
        }

        /// <summary>How many stocks have gone extinct across every region.</summary>
        public int ExtinctCount()
        {
            int count = 0;

            foreach (RegionState region in Regions)
            {
                foreach (Stock stock in region.Stocks)
                {
                    if (stock.Extinct)
                        count++;
                }
            }
            return count;
        }
    }
}
