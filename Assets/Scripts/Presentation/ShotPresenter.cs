using DistrictControl.Fight;
using UnityEngine;

namespace DistrictControl.Presentation
{
    public sealed class ShotPresenter : MonoBehaviour
    {
        [SerializeField] private bool enabledFx = true;

        private void OnEnable()
        {
            Brawl.ShotFired += OnShotFired;
        }

        private void OnDisable()
        {
            Brawl.ShotFired -= OnShotFired;
        }

        private void OnShotFired(Battler shooter, Battler victim)
        {
            if (!enabledFx) return;
            ShotFx.Play(shooter, victim);
        }
    }
}
