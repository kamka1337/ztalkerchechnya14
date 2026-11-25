#nullable enable
using System.Linq;
using Content.Client._Chechnya.TacticalMap;
using Content.Client._Chechnya.TacticalMap.UI;
using Content.Client.Actions;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared.Actions;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._Chechnya;

[TestFixture]
public sealed class TacticalMapIntegrationTest
{
    [Test]
    public async Task TestChechWinterStartLateJoinAndOpenTacticalMap()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            DummyTicker = false,
            Connected = true,
            InLobby = true
        });

        var server = pair.Server;
        var client = pair.Client;

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(RTCVars.FailureLogLevel, LogLevel.Error);
            server.CfgMan.SetCVar(CCVars.GameLobbyDefaultPreset, "STGamePreset");
            server.CfgMan.SetCVar(CCVars.GameMap, "STWorld");
        });
        await client.WaitPost(() =>
        {
            client.CfgMan.SetCVar(RTCVars.FailureLogLevel, LogLevel.Error);
        });

        var ticker = server.System<GameTicker>();
        await server.WaitPost(() => ticker.StartRound());
        await pair.RunTicksSync(20);

        Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));

        var stationSys = server.System<StationSystem>();
        var stations = stationSys.GetStations();
        Assert.That(stations.Count, Is.EqualTo(1), "Expected exactly 1 station on STWorld.");
        var station = stations.First();

        // Latejoin as ChechnyaRFShooter
        await server.WaitPost(() =>
        {
            var session = server.PlayerMan.Sessions.First();
            ticker.MakeJoinGame(session, station, "ChechnyaRFShooter");
        });

        await pair.RunTicksSync(20);

        EntityUid clientMob = default;
        await client.WaitAssertion(() =>
        {
            clientMob = client.AttachedEntity ?? default;
            Assert.That(client.EntMan.EntityExists(clientMob), Is.True, "Client should be attached to spawned mob.");

            var cActions = client.System<SharedActionsSystem>();
            var mapActions = cActions.GetActions(clientMob)
                .Where(a => client.MetaData(a.Owner).EntityPrototype?.ID == "ActionOpenTacticalMap")
                .ToList();

            Assert.That(mapActions.Count, Is.EqualTo(1), "Player should have exactly 1 ActionOpenTacticalMap button.");
            TestContext.Out.WriteLine($"CLIENT MOB NETENTITY: {client.EntMan.GetNetEntity(clientMob)}, ACTION NETENTITY: {client.EntMan.GetNetEntity(mapActions[0].Owner)}");

            // Trigger the tactical map action just like clicking the hotbar button
            var clientActionsSys = client.System<ActionsSystem>();
            clientActionsSys.TriggerAction(mapActions[0]);
        });

        await pair.RunTicksSync(15);

        await client.WaitAssertion(() =>
        {
            var ui = client.ResolveDependency<IUserInterfaceManager>();
            var win = ui.WindowRoot.Children.OfType<TacticalMapWindow>().FirstOrDefault(w => w.IsOpen);
            Assert.That(win, Is.Not.Null, "TacticalMapWindow should be open.");

            var mapControl = FindChild<TacticalMapControl>(win!);
            Assert.That(mapControl, Is.Not.Null, "TacticalMapControl should exist inside TacticalMapWindow.");
            Assert.That(mapControl!.Points.Count, Is.EqualTo(5), "Expected 2 bases + 3 points (A, B, C).");
            Assert.That(mapControl.PlayerTeam, Is.EqualTo(1), "RF shooter should be on team 1.");
        });

        // Respawn (simulates dying and returning to lobby) while map window was open, then join as CRI
        await server.WaitPost(() =>
        {
            var session = server.PlayerMan.Sessions.First();
            ticker.Respawn(session);
        });
        await pair.RunTicksSync(20);

        await server.WaitPost(() =>
        {
            var session = server.PlayerMan.Sessions.First();
            ticker.MakeJoinGame(session, station, "ChechnyaCRIShooter");
        });
        await pair.RunTicksSync(20);

        await client.WaitAssertion(() =>
        {
            var secondMob = client.AttachedEntity ?? default;
            Assert.That(client.EntMan.EntityExists(secondMob), Is.True, "Client should be attached to second spawned mob.");

            var cActions = client.System<SharedActionsSystem>();
            var mapActions = cActions.GetActions(secondMob)
                .Where(a => client.MetaData(a.Owner).EntityPrototype?.ID == "ActionOpenTacticalMap")
                .ToList();

            Assert.That(mapActions.Count, Is.EqualTo(1), "Second character should have ActionOpenTacticalMap button.");

            var clientActionsSys = client.System<ActionsSystem>();
            clientActionsSys.TriggerAction(mapActions[0]);
        });

        await pair.RunTicksSync(15);

        await client.WaitAssertion(() =>
        {
            var ui = client.ResolveDependency<IUserInterfaceManager>();
            var win = ui.WindowRoot.Children.OfType<TacticalMapWindow>().FirstOrDefault(w => w.IsOpen);
            Assert.That(win, Is.Not.Null, "TacticalMapWindow should open for second character after respawn.");

            var mapControl = FindChild<TacticalMapControl>(win!);
            Assert.That(mapControl, Is.Not.Null);
            Assert.That(mapControl!.PlayerTeam, Is.EqualTo(2), "CRI shooter should be on team 2.");
        });

        await server.WaitPost(() => ticker.RestartRound());
        await pair.CleanReturnAsync();
    }

    private static T? FindChild<T>(Control root) where T : Control
    {
        foreach (var child in root.Children)
        {
            if (child is T match)
                return match;

            if (FindChild<T>(child) is { } nested)
                return nested;
        }

        return null;
    }
}
