using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("PlayerX.Practice.Editor")]

namespace PlayerX.Practice
{
    // Only track objects allocated by this view. Project assets loaded through
    // Resources, the host scene and the caller's root remain caller-owned.
    internal sealed class ViewAssets : System.IDisposable
    {
        private readonly List<Object> owned = new List<Object>();
        public T Keep<T>(T value) where T : Object
        {
            owned.Add(value);
            return value;
        }

        public void Dispose()
        {
            foreach (var item in owned)
            {
                if (!item) continue;
                if (Application.isPlaying) Object.Destroy(item);
                else Object.DestroyImmediate(item);
            }
            owned.Clear();
        }
    }
}
