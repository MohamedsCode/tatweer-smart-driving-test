using System;
using UnityEngine;

namespace DesertDrive
{
    public enum InstructionKind
    {
        Turn,               // enter junction 'node' and leave it on 'exitSegment'
        StopAtRedLight,     // signalised 'approach': stop completely before the line on red, go on green
        YieldAtCrossing,    // 'crossing': a pedestrian crosses; let them pass (no fail-to-yield / contact)
        StopSignTurn,       // stop-controlled 'approach' at 'node': full stop, then leave on 'exitSegment'
        ReachDestination    // stop within 'destinationRadius' of 'destination'
    }

    public enum InstructionResult { Pending, Successful, Failed }

    [Serializable]
    public class InstructionStep
    {
        public string title = "Turn right";
        [TextArea(2, 4)] public string prompt = "At the junction ahead, turn right.";
        [Tooltip("Resources/Voice/Instructions/<voiceId>.wav")]
        public string voiceId = "instr1";
        public InstructionKind kind;
        [Header("Road network references (RoadNetworkData indices)")]
        public int node = -1;
        public int approach = -1;
        public int exitSegment = -1;
        public int crossing = -1;
        [Tooltip("Segments the car may use while this instruction is active (outside junctions). Leaving them re-routes the car.")]
        public int[] routeSegments = new int[0];
        [Header("Destination (ReachDestination)")]
        public Vector3 destination;
        public float destinationRadius = 7f;
        [Header("Recovery: where the car is placed if it leaves the route")]
        public Vector3 resumePosition;
        public Vector3 resumeForward = Vector3.forward;
        [Header("Feedback")]
        public string successText = "Well done.";
        public string failText = "That was not completed correctly.";
        public float timeLimit = 150f;
    }

    // Data-driven five-instruction drive. Built from the real road network by the editor tool
    // (WorldBuilder op "qa-route") and editable in the Inspector.
    [CreateAssetMenu(menuName = "Desert Drive/Instruction Route")]
    public class InstructionRoute : ScriptableObject
    {
        public string introText = "Welcome. I will give you five driving instructions. Complete at least four to pass.";
        public string introVoiceId = "intro";
        public InstructionStep[] steps = new InstructionStep[5];
        public int passThreshold = 4;
    }
}
