using Kingmaker.EntitySystem.Entities;

namespace Qqyx3RExpansion.NineSwords;

/// <summary>Public payload for the three independent White Raven triggers served by QqyxCore.</summary>
public sealed record WhiteRavenReactionOffer(UnitEntityData Initiator, UnitEntityData Reactor,
    UnitEntityData Enemy, float MaxMoveFeet);
