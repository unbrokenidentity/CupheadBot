using System;
using UnityEngine;

namespace CupheadBot
{
    internal static class GroundPlanner
    {
        private const int RootBeamWidth = 11;
        private const int BeamWidth = 11;
        private const int MaxCandidates = 160;

        private struct BeamNode
        {
            public SimState State;
            public GroundManeuver RootAction;
            public GroundManeuver Action0;
            public GroundManeuver Action1;
            public GroundManeuver Action2;
            public GroundManeuver Action3;
            public bool UsedDash;
            public float IntermediateScore;
        }

        private static readonly GroundManeuver[] _actions = (GroundManeuver[])Enum.GetValues(typeof(GroundManeuver));
        private static readonly BeamNode[] _beamCurr = new BeamNode[RootBeamWidth];
        private static readonly BeamNode[] _beamNext = new BeamNode[MaxCandidates];
        private static readonly SimResult[] _finalResults = new SimResult[MaxCandidates];
        private static readonly float[] _finalScores = new float[MaxCandidates];
        private static readonly bool[] _usedRoot = new bool[16];
        private static readonly int[] _usedRootCount = new int[16];
        private static readonly bool[] _pickedCand = new bool[MaxCandidates];
        private static readonly int[] _topCandIndices = new int[5];

        public static GroundManeuver Plan(
            WorldState state,
            float dt,
            float arenaCenterX,
            float bestSafePlatX,
            float lowestPlatY,
            int startPlatIdx,
            bool onDyingPlat,
            bool onFallThrough,
            GroundManeuver lastManeuver,
            out SimResult bestResult,
            out float bestScore,
            out bool anyGroundSafe,
            Vector2[] predictedPathOut)
        {
            GroundSimulator.PrepareFrame(state, dt);
            GroundScorer.ScoringContext scoreCtx = GroundScorer.CreateContext(state, dt, arenaCenterX, lowestPlatY, startPlatIdx);
            SimState rootState = GroundSimulator.CreateInitialState(state, startPlatIdx);

            // Step 0: expand all feasible root actions
            int candCount = 0;
            int step0Len = GroundManeuvers.StepLengths[0];
            for (int a = 0; a < _actions.Length; a++)
            {
                GroundManeuver man = _actions[a];
                if (!GroundManeuvers.IsStepFeasible(man, state, rootState, true, onFallThrough, lowestPlatY))
                    continue;

                SimState next = rootState;
                GroundSimulator.SimulateStep(state, ref next, man, 0, step0Len, dt, null);

                _beamNext[candCount++] = new BeamNode
                {
                    State = next,
                    RootAction = man,
                    Action0 = man,
                    UsedDash = GroundManeuvers.IsDash(man),
                    IntermediateScore = GroundScorer.ScoreIntermediate(state, next, scoreCtx, bestSafePlatX)
                };
            }

            int currCount = SelectDiverseBeam(candCount, RootBeamWidth, ensureGroundNode: true);

            // Steps 1..3: expand beam with root-action diversity preserved
            for (int step = 1; step < GroundManeuvers.NumSteps; step++)
            {
                candCount = 0;
                int tickStart = GroundManeuvers.StepStarts[step];
                int stepLen = GroundManeuvers.StepLengths[step];

                for (int b = 0; b < currCount; b++)
                {
                    BeamNode parent = _beamCurr[b];
                    bool stepOnFallPlat = parent.State.Grounded && parent.State.PlatIdx >= 0 &&
                                          parent.State.PlatIdx < state.Platforms.Count &&
                                          state.Platforms[parent.State.PlatIdx].CanFallThrough;

                    for (int a = 0; a < _actions.Length; a++)
                    {
                        if (candCount >= MaxCandidates) break;
                        GroundManeuver man = _actions[a];

                        if (!GroundManeuvers.IsStepFeasible(man, state, parent.State, false, stepOnFallPlat, lowestPlatY))
                            continue;

                        SimState next = parent.State;
                        GroundSimulator.SimulateStep(state, ref next, man, tickStart, stepLen, dt, null);

                        BeamNode child = parent;
                        child.State = next;
                        if (step == 1) child.Action1 = man;
                        else if (step == 2) child.Action2 = man;
                        else child.Action3 = man;
                        if (GroundManeuvers.IsDash(man)) child.UsedDash = true;
                        child.IntermediateScore = GroundScorer.ScoreIntermediate(state, next, scoreCtx, bestSafePlatX);
                        _beamNext[candCount++] = child;
                    }
                }

                if (step < GroundManeuvers.NumSteps - 1)
                    currCount = SelectDiverseBeam(candCount, BeamWidth, ensureGroundNode: true);
            }

            // Finalize and check if any Ground root trajectory survived safely
            anyGroundSafe = false;
            float bestGroundMinDist = -9999f;
            for (int i = 0; i < candCount; i++)
            {
                _finalResults[i] = GroundSimulator.FinalizeResult(state, _beamNext[i].State, GroundManeuvers.Horizon, dt);
                bool endsOnDying = _finalResults[i].EndOnPlatform && GroundScorer.IsPlatformDyingCached(_finalResults[i].EndPlatIdx);
                bool endsSafeOnFloor = !state.FloorIsDangerous || _finalResults[i].EndOnPlatform;
                if (!onDyingPlat && !endsOnDying && endsSafeOnFloor &&
                    GroundManeuvers.IsGround(_beamNext[i].RootAction) &&
                    !_finalResults[i].AnyHit && !_finalResults[i].EndFallingOverDanger)
                {
                    anyGroundSafe = true;
                    if (_finalResults[i].MinHazardDist > bestGroundMinDist)
                        bestGroundMinDist = _finalResults[i].MinHazardDist;
                }
            }

            int bestIdx = 0;
            bestScore = float.NegativeInfinity;
            for (int i = 0; i < candCount; i++)
            {
                float s = GroundScorer.Score(
                    state,
                    _beamNext[i].RootAction,
                    _beamNext[i].UsedDash,
                    _finalResults[i],
                    scoreCtx,
                    bestSafePlatX,
                    lowestPlatY,
                    startPlatIdx,
                    anyGroundSafe,
                    bestGroundMinDist);

                if (_beamNext[i].RootAction == lastManeuver)
                    s += GroundManeuvers.IsJump(lastManeuver) ? 90f : 45f;

                _finalScores[i] = s;
                if (s > bestScore)
                {
                    bestScore = s;
                    bestIdx = i;
                }
            }

            BeamNode winner = _beamNext[bestIdx];
            bestResult = _finalResults[bestIdx];

            ReplaySequence(state, rootState, winner, dt, predictedPathOut);
            RecordTopRootCandidates(candCount, bestIdx);

            // Replay top alternative branches when the overlay is visible
            GroundBrain.AltPathCount = 0;
            if (DebugOverlay.Enabled)
            {
                int altTotal = Mathf.Min(GroundBrain.LastCandidateCount - 1, GroundBrain.MaxAltPaths);
                for (int k = 0; k < altTotal; k++)
                {
                    int altCandIdx = _topCandIndices[k + 1];
                    ReplaySequence(state, rootState, _beamNext[altCandIdx], dt, GroundBrain.AltPaths[k]);
                    var r = _finalResults[altCandIdx];
                    GroundBrain.AltPathHits[k] = r.AnyHit || r.EndFallingOverDanger;
                    GroundBrain.AltPathCount++;
                }
            }

            return winner.RootAction;
        }

        private static void ReplaySequence(WorldState state, in SimState rootState, in BeamNode node, float dt, Vector2[] pathOut)
        {
            SimState replay = rootState;
            GroundSimulator.SimulateStep(state, ref replay, node.Action0, GroundManeuvers.StepStarts[0], GroundManeuvers.StepLengths[0], dt, pathOut);
            GroundSimulator.SimulateStep(state, ref replay, node.Action1, GroundManeuvers.StepStarts[1], GroundManeuvers.StepLengths[1], dt, pathOut);
            GroundSimulator.SimulateStep(state, ref replay, node.Action2, GroundManeuvers.StepStarts[2], GroundManeuvers.StepLengths[2], dt, pathOut);
            GroundSimulator.SimulateStep(state, ref replay, node.Action3, GroundManeuvers.StepStarts[3], GroundManeuvers.StepLengths[3], dt, pathOut);
        }

        // Picks top unique RootActions first, then fills remaining slots so Walk->Jump sequences aren't pruned
        private static int SelectDiverseBeam(int candCount, int limit, bool ensureGroundNode)
        {
            if (candCount <= 0) return 0;

            Array.Clear(_usedRootCount, 0, _usedRootCount.Length);
            Array.Clear(_pickedCand, 0, candCount);
            int count = 0;
            int distinctLimit = Math.Min(limit, 7);

            while (count < distinctLimit && count < candCount)
            {
                int bestIdx = -1;
                float bestScore = float.NegativeInfinity;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedCand[i]) continue;
                    int r = (int)_beamNext[i].RootAction;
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
                _usedRootCount[(int)_beamNext[bestIdx].RootAction]++;
            }

            if (ensureGroundNode && count > 0)
            {
                bool hasGround = false;
                for (int i = 0; i < count; i++)
                {
                    if (GroundManeuvers.IsGround(_beamCurr[i].RootAction)) { hasGround = true; break; }
                }
                if (!hasGround)
                {
                    int bestGround = -1;
                    float bestGroundScore = float.NegativeInfinity;
                    for (int j = 0; j < candCount; j++)
                    {
                        if (GroundManeuvers.IsGround(_beamNext[j].RootAction) && _beamNext[j].IntermediateScore > bestGroundScore)
                        {
                            bestGroundScore = _beamNext[j].IntermediateScore;
                            bestGround = j;
                        }
                    }
                    if (bestGround >= 0)
                    {
                        _beamCurr[count - 1] = _beamNext[bestGround];
                        _pickedCand[bestGround] = true;
                        _usedRootCount[(int)_beamNext[bestGround].RootAction]++;
                    }
                }
            }

            while (count < limit && count < candCount)
            {
                int bestIdx = -1;
                float bestScore = float.NegativeInfinity;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedCand[i]) continue;
                    int r = (int)_beamNext[i].RootAction;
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
                _usedRootCount[(int)_beamNext[bestIdx].RootAction]++;
            }

            return count;
        }

        private static void RecordTopRootCandidates(int candCount, int bestIdx)
        {
            Array.Clear(_usedRoot, 0, _usedRoot.Length);
            GroundBrain.LastCandidateCount = 0;

            AddCandidate(bestIdx);
            _usedRoot[(int)_beamNext[bestIdx].RootAction] = true;

            while (GroundBrain.LastCandidateCount < GroundBrain.LastCandidates.Length)
            {
                int nextIdx = -1;
                float nextScore = float.NegativeInfinity;
                for (int i = 0; i < candCount; i++)
                {
                    int r = (int)_beamNext[i].RootAction;
                    if (_usedRoot[r]) continue;
                    if (_finalScores[i] > nextScore)
                    {
                        nextScore = _finalScores[i];
                        nextIdx = i;
                    }
                }
                if (nextIdx < 0) break;
                AddCandidate(nextIdx);
                _usedRoot[(int)_beamNext[nextIdx].RootAction] = true;
            }
        }

        private static void AddCandidate(int idx)
        {
            int slot = GroundBrain.LastCandidateCount;
            _topCandIndices[slot] = idx;
            var r = _finalResults[idx];
            GroundBrain.LastCandidates[slot] = new CandidateInfo
            {
                Name = _beamNext[idx].RootAction.ToString(),
                Score = _finalScores[idx],
                AnyHit = r.AnyHit,
                HitTick = r.FirstHitTick,
                MinDist = r.MinHazardDist,
                FallDanger = r.EndFallingOverDanger,
                EndOnPlat = r.EndOnPlatform
            };
            GroundBrain.LastCandidateCount = slot + 1;
        }
    }
}