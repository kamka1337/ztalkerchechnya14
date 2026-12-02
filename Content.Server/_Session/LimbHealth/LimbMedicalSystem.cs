using Content.Shared._Session.LimbHealth;
using Content.Shared.Charges.Components;
using Content.Shared.Charges.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;

namespace Content.Server._Session.LimbHealth;

public sealed class LimbMedicalSystem : EntitySystem
{
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedBodyTargetingSystem _targeting = default!;
    [Dependency] private readonly LimbHealthSystem _limbs = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly SharedChargesSystem _charges = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solutions = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LimbSyringeComponent, AfterInteractEvent>(OnSyringeInteract);
        SubscribeLocalEvent<LimbSyringeComponent, UseInHandEvent>(OnSyringeUseInHand);
        SubscribeLocalEvent<LimbSyringeComponent, LimbSyringeDoAfterEvent>(OnSyringeDoAfter);

        SubscribeLocalEvent<LimbSurgeryToolComponent, AfterInteractEvent>(OnSurgeryInteract);
        SubscribeLocalEvent<LimbSurgeryToolComponent, UseInHandEvent>(OnSurgeryUseInHand);
        SubscribeLocalEvent<LimbSurgeryToolComponent, LimbSurgeryDoAfterEvent>(OnSurgeryDoAfter);

        SubscribeLocalEvent<LimbBleedCureComponent, AfterInteractEvent>(OnBleedCureInteract);
        SubscribeLocalEvent<LimbBleedCureComponent, UseInHandEvent>(OnBleedCureUseInHand);
        SubscribeLocalEvent<LimbBleedCureComponent, LimbBleedCureDoAfterEvent>(OnBleedCureDoAfter);
    }

    private LimbType GetSelected(EntityUid user)
    {
        return _targeting.TryGetSelected(user, out var limb) ? limb : LimbType.Chest;
    }

    private void OnSyringeInteract(Entity<LimbSyringeComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (StartSyringe(ent, args.User, target))
            args.Handled = true;
    }

    private void OnSyringeUseInHand(Entity<LimbSyringeComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (StartSyringe(ent, args.User, args.User))
            args.Handled = true;
    }

    private bool StartSyringe(Entity<LimbSyringeComponent> ent, EntityUid user, EntityUid target)
    {
        if (!HasComp<LimbHealthComponent>(target))
            return false;

        if (ent.Comp.Spent)
        {
            _popup.PopupEntity("Шприц уже использован.", ent.Owner, user);
            return true;
        }

        var limb = GetSelected(user);

        if (_limbs.IsDestroyed(target, limb))
        {
            _popup.PopupEntity("Конечность выбита - шприц не поможет.", target, user);
            return true;
        }

        var ev = new LimbSyringeDoAfterEvent(limb);
        var doAfter = new DoAfterArgs(EntityManager, user, ent.Comp.Delay, ev, ent.Owner, target, ent.Owner)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnHandChange = true,
            BlockDuplicate = true,
        };
        _doAfter.TryStartDoAfter(doAfter);
        return true;
    }

    private void OnSyringeDoAfter(Entity<LimbSyringeComponent> ent, ref LimbSyringeDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Args.Target is not { } target)
            return;

        args.Handled = true;

        if (ent.Comp.Spent || !TryComp<LimbHealthComponent>(target, out var comp))
            return;

        if (_limbs.IsDestroyed(target, args.Limb, comp))
            return;

        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var solnEntity, out var solution)
            || solution.Volume <= 0)
        {
            _popup.PopupEntity("Шприц пуст.", ent.Owner, args.Args.User);
            return;
        }

        var anyInjected = false;
        foreach (var reagentQty in solution.Contents.ToArray())
        {
            if (!LimbReagents.All.ContainsKey(reagentQty.Reagent.Prototype))
                continue;
            _limbs.InjectLimbDose(target, args.Limb, reagentQty.Reagent.Prototype, comp);
            anyInjected = true;
        }

        _solutions.RemoveAllSolution(solnEntity.Value);

        if (!anyInjected)
        {
            _popup.PopupEntity("В шприце нет подходящего препарата.", ent.Owner, args.Args.User);
        }

        SpendSyringe(ent);
    }

    private void SpendSyringe(Entity<LimbSyringeComponent> ent)
    {
        ent.Comp.Spent = true;
        _appearance.SetData(ent.Owner, SyringeVisuals.Spent, true);
    }

    private void OnBleedCureInteract(Entity<LimbBleedCureComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (StartBleedCure(ent, args.User, target))
            args.Handled = true;
    }

    private void OnBleedCureUseInHand(Entity<LimbBleedCureComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (StartBleedCure(ent, args.User, args.User))
            args.Handled = true;
    }

    private bool StartBleedCure(Entity<LimbBleedCureComponent> ent, EntityUid user, EntityUid target)
    {
        if (!HasComp<LimbHealthComponent>(target))
            return false;

        if (ent.Comp.Spent)
        {
            _popup.PopupEntity("Уже использовано.", ent.Owner, user);
            return true;
        }

        var limb = GetSelected(user);

        if (ent.Comp.ArmsLegsOnly && !(limb.IsArm() || limb.IsLeg()))
        {
            _popup.PopupEntity("Это средство накладывается только на руки и ноги.", target, user);
            return true;
        }

        if (!_limbs.TryGetBleed(target, limb, out var heavy))
        {
            _popup.PopupEntity("На этой конечности нет кровотечения.", target, user);
            return true;
        }

        if (heavy && !ent.Comp.CuresHeavy)
        {
            _popup.PopupEntity("Это средство не останавливает сильное кровотечение.", target, user);
            return true;
        }

        if (!heavy && !ent.Comp.CuresLight)
        {
            _popup.PopupEntity("Это средство предназначено только для сильных кровотечений.", target, user);
            return true;
        }

        var ev = new LimbBleedCureDoAfterEvent(limb);
        var doAfter = new DoAfterArgs(EntityManager, user, ent.Comp.Delay, ev, ent.Owner, target, ent.Owner)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnHandChange = true,
            BlockDuplicate = true,
        };
        _doAfter.TryStartDoAfter(doAfter);
        return true;
    }

    private void OnBleedCureDoAfter(Entity<LimbBleedCureComponent> ent, ref LimbBleedCureDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Args.Target is not { } target)
            return;

        args.Handled = true;

        if (ent.Comp.Spent)
            return;

        if (!_limbs.CureBleed(target, args.Limb, ent.Comp.CuresLight, ent.Comp.CuresHeavy))
            return;

        if (ent.Comp.HealBloodloss > 0)
            _limbs.HealLimbDamageType(target, args.Limb, "Bloodloss", ent.Comp.HealBloodloss);

        if (TryComp<LimitedChargesComponent>(ent.Owner, out _))
        {
            _charges.TryUseCharge(ent.Owner);
            if (_charges.IsEmpty(ent.Owner))
                QueueDel(ent.Owner);
        }
        else
        {
            ent.Comp.Spent = true;
            _appearance.SetData(ent.Owner, SyringeVisuals.Spent, true);
        }
    }

    private void OnSurgeryInteract(Entity<LimbSurgeryToolComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (StartSurgery(ent, args.User, target))
            args.Handled = true;
    }

    private void OnSurgeryUseInHand(Entity<LimbSurgeryToolComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (StartSurgery(ent, args.User, args.User))
            args.Handled = true;
    }

    private bool StartSurgery(Entity<LimbSurgeryToolComponent> ent, EntityUid user, EntityUid target)
    {
        if (!TryComp<LimbHealthComponent>(target, out var comp))
            return false;

        if (_mobState.IsDead(target))
        {
            _popup.PopupEntity("Бесполезно - пациент мёртв.", target, user);
            return false;
        }

        var limb = GetSelected(user);

        if (limb == LimbType.Head)
        {
            _popup.PopupEntity("Это ранение необратимо - зашить невозможно.", target, user);
            return false;
        }

        if (!comp.Limbs.TryGetValue(limb, out var st) || !st.Destroyed)
        {
            _popup.PopupEntity("Эта конечность не выбита.", target, user);
            return false;
        }

        if (ent.Comp.Stage == LimbSurgeryStage.Scissors && !comp.NeedledLimbs.Contains(limb))
        {
            _popup.PopupEntity("Сначала введите мед. иглу.", target, user);
            return false;
        }

        if (ent.Comp.Stage == LimbSurgeryStage.Needle && comp.NeedledLimbs.Contains(limb))
        {
            _popup.PopupEntity("Игла уже введена - используйте тактические ножницы.", target, user);
            return false;
        }

        if (TryComp<LimitedChargesComponent>(ent.Owner, out var charges) && _charges.IsEmpty(ent.Owner))
        {
            _popup.PopupEntity("Заряды исчерпаны.", ent.Owner, user);
            return false;
        }

        var ev = new LimbSurgeryDoAfterEvent(ent.Comp.Stage, limb);
        var doAfter = new DoAfterArgs(EntityManager, user, ent.Comp.Delay, ev, ent.Owner, target, ent.Owner)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnHandChange = true,
            BlockDuplicate = true,
        };
        return _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnSurgeryDoAfter(Entity<LimbSurgeryToolComponent> ent, ref LimbSurgeryDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Args.Target is not { } target)
            return;

        args.Handled = true;

        if (!TryComp<LimbHealthComponent>(target, out var comp))
            return;

        if (_mobState.IsDead(target))
            return;

        if (args.Limb == LimbType.Head)
            return;

        if (!comp.Limbs.TryGetValue(args.Limb, out var st) || !st.Destroyed)
            return;

        if (args.Stage == LimbSurgeryStage.Needle)
        {
            comp.NeedledLimbs.Add(args.Limb);
            _popup.PopupEntity("Мед. нить наложена. Завершите тактическими ножницами.", target, args.Args.User);
            if (TryComp<LimitedChargesComponent>(ent.Owner, out _))
            {
                _charges.TryUseCharge(ent.Owner);
                if (_charges.IsEmpty(ent.Owner))
                    QueueDel(ent.Owner);
            }
            else
            {
                QueueDel(ent.Owner);
            }
        }
        else if (args.Stage == LimbSurgeryStage.Scissors)
        {
            if (!comp.NeedledLimbs.Contains(args.Limb))
                return;

            comp.NeedledLimbs.Remove(args.Limb);
            _limbs.RestoreDestroyedLimb(target, args.Limb, comp);
            _popup.PopupEntity("Конечность восстановлена.", target, args.Args.User);
            if (TryComp<LimitedChargesComponent>(ent.Owner, out _))
            {
                _charges.TryUseCharge(ent.Owner);
                if (_charges.IsEmpty(ent.Owner))
                    QueueDel(ent.Owner);
            }
        }
        else if (args.Stage == LimbSurgeryStage.Full)
        {
            comp.NeedledLimbs.Remove(args.Limb);
            _limbs.RestoreDestroyedLimb(target, args.Limb, comp);
            _popup.PopupEntity("Конечность восстановлена.", target, args.Args.User);
            if (TryComp<LimitedChargesComponent>(ent.Owner, out _))
            {
                _charges.TryUseCharge(ent.Owner);
                if (_charges.IsEmpty(ent.Owner))
                    QueueDel(ent.Owner);
            }
        }
    }
}
