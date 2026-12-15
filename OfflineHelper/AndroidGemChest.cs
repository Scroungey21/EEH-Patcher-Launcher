#if EEH_ANDROID
using System;
using System.Collections;
using System.Collections.Generic;

namespace EEHOffline
{
    internal static class AndroidGemChest
    {
        internal static Dictionary<byte, object> Draw(bool crystal, Random random)
        {
            Type helper = GameTypes.T("Common.Helpers.CraftHelper");
            var settings = (IDictionary)Reflect.GetField(null, helper, "GemsSettings");
            string chance = crystal ? "ChestChanceCrystal" : "ChestChanceRegular";
            var candidates = new List<KeyValuePair<int, double>>();
            double total = 0;
            foreach (DictionaryEntry entry in settings)
            {
                object parameters = Reflect.GetProp(entry.Value, entry.Value.GetType(), "Params");
                double weight = Convert.ToDouble(Reflect.GetProp(parameters, parameters.GetType(), chance));
                if (weight <= 0) continue;

                int id = Convert.ToInt32(entry.Key);
                object item = GameTypes.GetBaseItem(id);
                if (item == null || GameTypes.BaseItemId16(item) != id) continue;
                if (Reflect.GetField(item, GameTypes.InvBaseItemT, "slot").ToString() != "Gem") continue;

                total += weight;
                candidates.Add(new KeyValuePair<int, double>(id, total));
            }

            double draw = random.NextDouble() * total;
            foreach (var candidate in candidates)
            {
                if (draw < candidate.Value)
                    return Wire.ItemDict(GameTypes.ItemCreate(candidate.Key, 1));
            }
            return null;
        }
    }
}
#endif
