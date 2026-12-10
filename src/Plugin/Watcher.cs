using System;
using UnityEngine;

namespace StageTourEnhanced
{
    public class Watcher : MonoBehaviour
    {
        public Watcher(IntPtr ptr) : base(ptr) { }

        private float _next;
        private bool _sentryChecked;

        private void Update()
        {
            ApiGuard.Tick();
            AutoPlay.PollHotkey();
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 2f;

            if (!_sentryChecked && Time.unscaledTime > 5f)
            {
                _sentryChecked = true;
                SentryBlock.CloseIfRunning();
            }
            Ownership.Poll();
        }
    }
}
