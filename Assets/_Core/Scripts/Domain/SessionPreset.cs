using System;
using System.Collections.Generic;

namespace AnimeWheel.Domain
{
    [Serializable]
    internal sealed class CandidateWeight
    {
        public string Id;
        public double Value;
    }

    [Serializable]
    internal sealed class SessionPreset
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name;
        public string Pack;
        public string GroupId;
        public WheelMode Mode;
        public int GroupSize;
        public int MinimumSeconds;
        public int MaximumSeconds;
        public List<string> SelectedIds = new();
        public bool IncludeWatched;
        public bool Automatic;
        public bool External;
        public bool UseWeights;
        public SpinTimings Timings;
        public List<WheelCandidate> Entries = new();
        public List<CandidateWeight> Weights = new();
    }
}
