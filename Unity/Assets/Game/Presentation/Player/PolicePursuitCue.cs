using Mongscape.Domain;
using UnityEngine;

namespace Mongscape.Presentation
{
    // Alert state only: the section's chaser is right behind (ChaseTuning.DangerGap). No camera-space geometry is created.
    public sealed class PolicePursuitCue : MonoBehaviour
    {
        private RunSession run;
        public bool Visible=>run!=null&&!run.Paused&&run.ChaserDanger&&run.Chaser.Kind!=ChaserKind.Lion;
        public void Configure(RunSession session){run=session;}
    }
}
