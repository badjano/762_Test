using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine.Jobs;

namespace DistrictControl.Fight
{
    /// <summary>
    /// Sole owner of unit transform movement. Writes updated positions so the proximity
    /// scan can reuse them without a second main-thread transform read.
    /// </summary>
    [BurstCompile]
    public struct MoveToSlotJob : IJobParallelForTransform
    {
        [ReadOnly] public NativeArray<float3> Goals;
        [ReadOnly] public NativeArray<byte> Moving;
        public NativeArray<byte> Arrived;
        public NativeArray<float3> Positions;
        public float Speed;
        public float Dt;
        public float ArriveDist;

        public void Execute(int index, TransformAccess transform)
        {
            float3 pos = transform.position;

            if (Moving[index] == 0)
            {
                Arrived[index] = 0;
                Positions[index] = pos;
                return;
            }

            float3 goal = Goals[index];
            float3 delta = goal - pos;
            float dist = math.length(delta);

            if (dist <= ArriveDist)
            {
                Arrived[index] = 1;
                Positions[index] = pos;
                return;
            }

            float step = Speed * Dt;
            float3 next = step >= dist ? goal : pos + delta * (step / dist);
            transform.position = next;
            Positions[index] = next;
            Arrived[index] = (byte)(math.distance(next, goal) <= ArriveDist ? 1 : 0);
        }
    }

    /// <summary>
    /// Burst proximity scan over job-written positions — replaces Physics.OverlapSphere.
    /// </summary>
    [BurstCompile]
    public struct ProximityScanJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<float3> Positions;
        [ReadOnly] public NativeArray<int> Factions;
        [ReadOnly] public NativeArray<byte> Alive;
        [ReadOnly] public NativeArray<byte> InFight;
        [ReadOnly] public NativeArray<float> Radius;
        [ReadOnly] public NativeArray<int> OnlyEngage;
        public int Count;

        public NativeArray<int> NearestEnemy;
        public NativeArray<int> NearestAlly;

        public void Execute(int index)
        {
            NearestEnemy[index] = -1;
            NearestAlly[index] = -1;

            if (Alive[index] == 0) return;

            int fi = Factions[index];
            if (fi == 0) return;

            float3 p = Positions[index];
            float r2 = Radius[index] * Radius[index];
            int only = OnlyEngage[index];

            float bestEnemy = float.MaxValue;
            float bestAlly = float.MaxValue;
            int enemy = -1;
            int ally = -1;

            for (int j = 0; j < Count; j++)
            {
                if (j == index || Alive[j] == 0) continue;

                int fj = Factions[j];
                if (fj == 0) continue;

                float3 d = Positions[j] - p;
                float dd = math.lengthsq(d);
                if (dd > r2) continue;

                if (fj != fi)
                {
                    if (only != 0 && fj != only) continue;
                    if (dd < bestEnemy)
                    {
                        bestEnemy = dd;
                        enemy = j;
                    }
                }
                else
                {
                    if (only != 0) continue;
                    if (InFight[j] == 0) continue;
                    if (dd < bestAlly)
                    {
                        bestAlly = dd;
                        ally = j;
                    }
                }
            }

            NearestEnemy[index] = enemy;
            NearestAlly[index] = ally;
        }
    }
}
