using Kingmaker.EntitySystem.Entities;

namespace Qqyx3RExpansion.NineSwords;

internal static class MartialSourceDispatch {
    internal static MartialMoveSource Legacy(string key) => new(MartialTrack.Warblade, key);

    internal static int ClassLevel(UnitEntityData unit, MartialTrack track) =>
        unit != null && MartialClasses.Get(track) is {} career ? unit.Descriptor.Progression.GetClassLevel(career) : 0;

    internal static int Initiator(UnitEntityData unit, MartialTrack track) =>
        unit != null && MartialClasses.Get(track) is {} career ? MartialMythicInitiator.Calculate(unit.Descriptor,career) : 0;

    internal static bool HasCareer(UnitEntityData u) => System.Enum.GetValues(typeof(MartialTrack)).Cast<MartialTrack>().Any(t=>ClassLevel(u,t)>0);
}
