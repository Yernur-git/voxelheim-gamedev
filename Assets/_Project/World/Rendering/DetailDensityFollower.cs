using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.World
{
    /// <summary>
    /// Shows or hides the world's grass and flower detail chunks (renderers named AD_Detail* / AD_GDetail*) from
    /// <see cref="GraphicsQuality.DetailDensity"/>: the Low graphics tier hides them (about 80k triangles in the
    /// village view), Medium and High show them. Placed on the scene's environment root by GameSceneBuilder.
    /// </summary>
    public sealed class DetailDensityFollower : MonoBehaviour
    {
        private static readonly string[] Prefixes = { "AD_Detail", "AD_GDetail" };

        [SerializeField] private List<Renderer> details = new List<Renderer>();

        public IReadOnlyList<Renderer> Details => details;

        /// <summary>True for a grass / flower detail chunk renderer name.</summary>
        public static bool IsDetail(string rendererName)
        {
            foreach (var p in Prefixes)
                if (rendererName.StartsWith(p, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>Editor/builder: the detail renderers this component switches (anywhere in the scene).</summary>
        public int Collect(IEnumerable<Renderer> sceneRenderers)
        {
            details.Clear();
            foreach (var r in sceneRenderers)
                if (r != null && IsDetail(r.name)) details.Add(r);
            return details.Count;
        }

        private void OnEnable()
        {
            GraphicsQuality.Changed += Apply;
            Apply();
        }

        private void OnDisable() => GraphicsQuality.Changed -= Apply;

        private void Apply()
        {
            var show = GraphicsQuality.DetailDensity > 0.01f;
            for (var i = 0; i < details.Count; i++)
                if (details[i] != null && details[i].enabled != show) details[i].enabled = show;
        }
    }
}
