using Content.Shared.Movement.Systems;

namespace Content.Shared._Session.LimbHealth;

public sealed class LimbDebuffSystem : EntitySystem
{
    [Dependency] private readonly MovementSpeedModifierSystem _movement = default!;
    [Dependency] private readonly LimbHealthSystem _limbs = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LimbHealthComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshMovement);
        SubscribeLocalEvent<LimbDestroyedEvent>(OnLimbChanged);
        SubscribeLocalEvent<LimbRestoredEvent>(OnLimbRestored);
    }

    private void OnRefreshMovement(Entity<LimbHealthComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        var legs = _limbs.CountDestroyed(ent.Comp, l => l.IsLeg());
        var factor = legs switch
        {
            0 => 1f,
            1 => 0.67f,
            _ => 0.25f,
        };

        if (factor < 1f)
            args.ModifySpeed(factor);
    }

    private void OnLimbChanged(LimbDestroyedEvent args)
    {
        RefreshLimbDebuffs(args.Owner, args.Limb);
    }

    private void OnLimbRestored(LimbRestoredEvent args)
    {
        RefreshLimbDebuffs(args.Owner, args.Limb);
    }

    private void RefreshLimbDebuffs(EntityUid owner, LimbType limb)
    {
        if (limb.IsLeg())
            _movement.RefreshMovementSpeedModifiers(owner);
    }
}
