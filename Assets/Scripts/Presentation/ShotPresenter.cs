using DistrictControl.Fight;
using UnityEngine;

namespace DistrictControl.Presentation
{
    public sealed class ShotPresenter : MonoBehaviour
    {
        [SerializeField] private bool enabledFx = true;
        [SerializeField] private bool preferInjectedService;

        private IShotPresentation _presentation;

        public void Bind(IShotPresentation presentation)
        {
            _presentation = presentation;
            preferInjectedService = presentation != null;
        }

        private void OnEnable()
        {
            Brawl.ShotFired += OnShotFired;
        }

        private void OnDisable()
        {
            Brawl.ShotFired -= OnShotFired;
        }

        private void OnShotFired(ShotEvent shot)
        {
            if (!enabledFx) return;
            Resolve().Present(shot);
        }

        private IShotPresentation Resolve()
        {
            if (preferInjectedService && _presentation != null)
                return _presentation;
            return ShotFx.Shared;
        }
    }
}
