using System;
using System.Collections.Generic;
using System.Linq;

namespace Kessleract {
    public static class Loot {
        public static void AddTo(ProtoVessel vessel, System.Random random, double chancePerSlot) {
            var items = PartLoader.LoadedPartsList.Where(IsLoot).ToList();
            foreach (var part in vessel.protoPartSnapshots) {
                var container = part.partPrefab.FindModuleImplementing<ModuleInventoryPart>();
                if (container != null) {
                    Store(PickItems(container, items, random, chancePerSlot), part);
                }
            }
        }

        private static bool IsLoot(AvailablePart item) {
            return item.category == PartCategories.Cargo && item.partPrefab.isCargoPart() && VolumeOf(item) >= 0;
        }

        private static List<StoredPart> PickItems(
                ModuleInventoryPart container,
                List<AvailablePart> items,
                System.Random random,
                double chancePerSlot
            ) {
            var freeVolume = container.HasPackedVolumeLimit ? container.packedVolumeLimit : float.PositiveInfinity;
            var freeMass = container.HasMassLimit ? container.massLimit : float.PositiveInfinity;
            var picked = new List<StoredPart>();

            for (var slot = 0; slot < container.InventorySlots; slot++) {
                if (random.NextDouble() >= chancePerSlot) {
                    continue;
                }

                var fittingItems = items.Where(item => VolumeOf(item) <= freeVolume && MassOf(item) <= freeMass).ToList();
                if (fittingItems.Count == 0) {
                    break;
                }

                var pickedItem = PickByRarity(fittingItems, random);
                freeVolume -= VolumeOf(pickedItem);
                freeMass -= MassOf(pickedItem);
                picked.Add(ToStoredPart(pickedItem, slot));
            }

            return picked;
        }

        private static AvailablePart PickByRarity(List<AvailablePart> items, System.Random random) {
            var remaining = random.NextDouble() * items.Sum(FrequencyOf);
            return items.FirstOrDefault(item => (remaining -= FrequencyOf(item)) < 0) ?? items.Last();
        }

        // The square root keeps expensive items rare, but not practically impossible to find
        private static double FrequencyOf(AvailablePart item) {
            return 1 / Math.Sqrt(Math.Max(item.cost, 1));
        }

        private static float VolumeOf(AvailablePart item) {
            return item.partPrefab.FindModuleImplementing<ModuleCargoPart>().packedVolume;
        }

        private static float MassOf(AvailablePart item) {
            return item.partPrefab.mass + item.partPrefab.GetResourceMass();
        }

        private static StoredPart ToStoredPart(AvailablePart item, int slot) {
            var snapshot = new ProtoPartSnapshot(item.partPrefab, null);
            return new StoredPart(item.name, slot) {
                snapshot = snapshot,
                variantName = snapshot.moduleVariantName,
                quantity = 1,
                stackCapacity = snapshot.moduleCargoStackableQuantity,
            };
        }

        private static void Store(List<StoredPart> items, ProtoPartSnapshot part) {
            var inventory = part.FindModule(nameof(ModuleInventoryPart)).moduleValues;
            inventory.RemoveNodes("STOREDPARTS");
            var storedParts = inventory.AddNode("STOREDPARTS");
            items.ForEach(item => item.Save(storedParts.AddNode("STOREDPART")));

            if (items.Count > 0) {
                Log.Info($"Stored {string.Join(", ", items.Select(item => item.partName))} in {part.partName}");
            }
        }
    }
}
