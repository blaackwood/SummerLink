using System;
using UnityEngine;

namespace MscCoop.Plugin
{
    /// <summary>Applies the selected appearance to named clothing materials on a player rig.</summary>
    internal static class PlayerAppearance
    {
        public static int Apply(GameObject root, byte skinId)
        {
            if (root == null || skinId > 4) return 0;
            Color shirt;
            Color pants;
            GetColors(skinId, out shirt, out pants);
            int changed = 0;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;
                Material[] materials = renderer.materials;
                for (int j = 0; j < materials.Length; j++)
                {
                    Material material = materials[j];
                    if (material == null) continue;
                    string name = (material.name + " " + renderer.name + " " + renderer.gameObject.name).ToLowerInvariant();
                    if (name.Contains("shirt") || name.Contains("top") ||
                        name.Contains("sweater") || name.Contains("jacket") ||
                        name.Contains("upperclothes") || name.Contains("upper_clothes"))
                    {
                        material.color = shirt;
                        changed++;
                    }
                    else if (name.Contains("pants") || name.Contains("jeans") ||
                        name.Contains("trousers") || name.Contains("lowerclothes") ||
                        name.Contains("lower_clothes"))
                    {
                        material.color = pants;
                        changed++;
                    }
                }
            }
            return changed;
        }

        private static void GetColors(byte id, out Color shirt, out Color pants)
        {
            shirt = new Color(0.10f, 0.42f, 0.95f);
            pants = Color.white;
            switch (id)
            {
                case 1:
                    shirt = new Color(0.95f, 0.55f, 0.10f);
                    pants = new Color(0.60f, 0.65f, 0.85f);
                    break;
                case 2:
                    shirt = new Color(0.85f, 0.12f, 0.10f);
                    pants = new Color(0.45f, 0.45f, 0.55f);
                    break;
                case 3:
                    shirt = new Color(0.25f, 0.75f, 0.30f);
                    pants = new Color(1.00f, 0.90f, 0.70f);
                    break;
                case 4:
                    shirt = new Color(0.14f, 0.14f, 0.16f);
                    pants = new Color(0.22f, 0.22f, 0.25f);
                    break;
            }
        }
    }
}