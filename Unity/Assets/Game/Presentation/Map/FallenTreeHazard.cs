using UnityEngine;
namespace Mongscape.Presentation.Map
{
    public sealed class FallenTreeHazard : MonoBehaviour, IRunnerAnimated
    {
        public Transform Pivot;
        public ObstacleController[] Hazards;
        // Where the fall starts and ends (metres ahead of the runner), and the hinge's rest place. The zoo's jumps set these
        // (ZooJumpView).
        public float From=32,To=14;
        public Vector3 Rest;
        public float Progress {get;private set;}
        public void Preview(float runnerZ)
        {
            Progress=Mathf.SmoothStep(0,1,Mathf.InverseLerp(From,To,transform.position.z-runnerZ));
            Pivot.localRotation=Quaternion.Euler(0,0,Mathf.Lerp(-4,90,Progress));
        }
    }
}
