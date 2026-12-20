using System;
using UnityEngine;

namespace CupheadBot
{
    internal static class PlanePlanner
    {
        private const int BeamWidth = 9;
        private const int MaxCandidates = 192;

        private struct BeamNode
        {
            public PlaneSimState State;
            public int RootIdx;
            public int Action0;
            public int Action1;
            public int Action2;
            public int Action3;
            public float IntermediateScore;
        }

        private static readonly BeamNode[] _beamCurr = new BeamNode[BeamWidth];
        private static readonly BeamNode[] _beamNext = new BeamNode[MaxCandidates];
        private static readonly PlaneSimResult[] _finalResults = new PlaneSimResult[MaxCandidates];
        private static readonly float[] _finalScores = new float[MaxCandidates];
        private static readonly bool[] _usedRoot = new bool[24];
        private static readonly int[] _usedRootCount = new int[24];
        private static readonly bool[] _pickedCand = new bool[MaxCandidates];
        private static readonly int[] _topCandIndices = new int[5];

        public static int Plan(
            WorldState state,
            float dt,
            int lastRootIdx,
            bool wasShrinkPressed,
            out PlaneSimResult bestResult,
            out float bestScore,
            Vector2[] predictedPathOut)
        {
            PlaneSimulator.PrepareFrame(state, dt);
            PlaneScorer.ScoringContext scoreCtx = PlaneScorer.CreateContext(state);
            PlaneSimState rootState = PlaneSimulator.CreateInitialState(state, wasShrinkPressed);

            // Step 0: evaluate all 18 root maneuvers
            int candCount = 0;
            int step0Len = PlaneManeuvers.StepLengths[0];
            for (int a = 0; a < PlaneManeuvers.All.Length; a++)
            {
                PlaneSimState next = rootState;
                PlaneSimulator.SimulateStep(state, ref next, a, 0, step0Len, dt, null);

                _beamNext[candCount++] = new BeamNode
                {
                    State = next,
                    RootIdx = a,
                    Action0 = a,
                    IntermediateScore = PlaneScorer.ScoreIntermediate(state, in next, in scoreCtx)
                };
            }

            int currCount = SelectDiverseBeam(candCount, BeamWidth);

            // Steps 1..3: multi-step lookahead preserving root diversity
            for (int step = 1; step < PlaneManeuvers.NumSteps; step++)
            {
                candCount = 0;
                int tickStart = PlaneManeuvers.StepStarts[step];
                int stepLen = PlaneManeuvers.StepLengths[step];

                for (int b = 0; b < currCount; b++)
                {
                    BeamNode parent = _beamCurr[b];
                    for (int a = 0; a < PlaneManeuvers.All.Length; a++)
                    {
                        if (candCount >= MaxCandidates) break;
                        if (!PlaneManeuvers.IsStepFeasible(a, in parent.State, stepLen, dt))
                            continue;

                        PlaneSimState next = parent.State;
                        PlaneSimulator.SimulateStep(state, ref next, a, tickStart, stepLen, dt, null);

                        BeamNode child = parent;
                        child.State = next;
                        if (step == 1) child.Action1 = a;
                        else if (step == 2) child.Action2 = a;
                        else child.Action3 = a;
                        child.IntermediateScore = PlaneScorer.ScoreIntermediate(state, in next, in scoreCtx);
                        _beamNext[candCount++] = child;
                    }
                }

                if (step < PlaneManeuvers.NumSteps - 1)
                    currCount = SelectDiverseBeam(candCount, BeamWidth);
            }

            int bestIdx = 0;
            bestScore = float.NegativeInfinity;
            for (int i = 0; i < candCount; i++)
            {
                _finalResults[i] = PlaneSimulator.FinalizeResult(in _beamNext[i].State);
                float s = PlaneScorer.Score(state, _beamNext[i].RootIdx, in _finalResults[i], in scoreCtx);
                if (_beamNext[i].RootIdx == lastRootIdx)
                    s += 40f;

                _finalScores[i] = s;
                if (s > bestScore)
                {
                    bestScore = s;
                    bestIdx = i;
                }
            }

            BeamNode winner = _beamNext[bestIdx];
            bestResult = _finalResults[bestIdx];

            ReplaySequence(state, in rootState, in winner, dt, predictedPathOut);
            RecordTopRootCandidates(candCount, bestIdx);

            PlaneBrain.AltPathCount = 0;
            if (DebugOverlay.Enabled)
            {
                int altTotal = Mathf.Min(PlaneBrain.LastCandidateCount - 1, PlaneBrain.MaxAltPaths);
                for (int k = 0; k < altTotal; k++)
                {
                    int altCandIdx = _topCandIndices[k + 1];
                    ReplaySequence(state, in rootState, in _beamNext[altCandIdx], dt, PlaneBrain.AltPaths[k]);
                    PlaneBrain.AltPathHits[k] = _finalResults[altCandIdx].AnyHit;
                    PlaneBrain.AltPathCount++;
                }
            }

            return winner.RootIdx;
        }

        private static void ReplaySequence(
            WorldState state, in PlaneSimState rootState, in BeamNode node, float dt, Vector2[] pathOut)
        {
            PlaneSimState replay = rootState;
            PlaneSimulator.SimulateStep(state, ref replay, node.Action0, PlaneManeuvers.StepStarts[0], PlaneManeuvers.StepLengths[0], dt, pathOut);
            PlaneSimulator.SimulateStep(state, ref replay, node.Action1, PlaneManeuvers.StepStarts[1], PlaneManeuvers.StepLengths[1], dt, pathOut);
            PlaneSimulator.SimulateStep(state, ref replay, node.Action2, PlaneManeuvers.StepStarts[2], PlaneManeuvers.StepLengths[2], dt, pathOut);
            PlaneSimulator.SimulateStep(state, ref replay, node.Action3, PlaneManeuvers.StepStarts[3], PlaneManeuvers.StepLengths[3], dt, pathOut);
        }

        private static int SelectDiverseBeam(int candCount, int limit)
        {
            if (candCount <= 0) return 0;

            Array.Clear(_usedRootCount, 0, _usedRootCount.Length);
            Array.Clear(_pickedCand, 0, candCount);
            int count = 0;

            // Pick best candidate for each unique root action first
            while (count < limit && count < candCount)
            {
                int bestIdx = -1;
                float bestScore = float.NegativeInfinity;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedCand[i]) continue;
                    int r = _beamNext[i].RootIdx;
                    if (_usedRootCount[r] > 0) continue;
                    if (_beamNext[i].IntermediateScore > bestScore)
                    {
                        bestScore = _beamNext[i].IntermediateScore;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0) break;

                _beamCurr[count++] = _beamNext[bestIdx];
                _pickedCand[bestIdx] = true;
                _usedRootCount[_beamNext[bestIdx].RootIdx]++;
            }

            // Fill any remaining slots with second-best branches
            while (count < limit && count < candCount)
            {
                int bestIdx = -1;
                float bestScore = float.NegativeInfinity;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedCand[i]) continue;
                    int r = _beamNext[i].RootIdx;
                    if (_usedRootCount[r] >= 2) continue;
                    if (_beamNext[i].IntermediateScore > bestScore)
                    {
                        bestScore = _beamNext[i].IntermediateScore;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0) break;

                _beamCurr[count++] = _beamNext[bestIdx];
                _pickedCand[bestIdx] = true;
                _usedRootCount[_beamNext[bestIdx].RootIdx]++;
            }

            return count;
        }

        private static void RecordTopRootCandidates(int candCount, int bestIdx)
        {
            Array.Clear(_usedRoot, 0, _usedRoot.Length);
            PlaneBrain.LastCandidateCount = 0;

            AddCandidate(bestIdx);
            _usedRoot[_beamNext[bestIdx].RootIdx] = true;

            while (PlaneBrain.LastCandidateCount < PlaneBrain.LastCandidates.Length)
            {
                int nextIdx = -1;
                float nextScore = float.NegativeInfinity;
                for (int i = 0; i < candCount; i++)
                {
                    int r = _beamNext[i].RootIdx;
                    if (_usedRoot[r]) continue;
                    if (_finalScores[i] > nextScore)
                    {
                        nextScore = _finalScores[i];
                        nextIdx = i;
                    }
                }
                if (nextIdx < 0) break;
                AddCandidate(nextIdx);
                _usedRoot[_beamNext[nextIdx].RootIdx] = true;
            }
        }

        private static void AddCandidate(int idx)
        {
            int slot = PlaneBrain.LastCandidateCount;
            _topCandIndices[slot] = idx;
            var r = _finalResults[idx];
            PlaneBrain.LastCandidates[slot] = new CandidateInfo
            {
                Name = PlaneManeuvers.All[_beamNext[idx].RootIdx].Label,
                Score = _finalScores[idx],
                AnyHit = r.AnyHit,
                HitTick = r.FirstHitTick,
                MinDist = r.MinHazardDist
            };
            PlaneBrain.LastCandidateCount = slot + 1;
        }
    }
}