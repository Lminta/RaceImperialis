using WolfSlop.Engine.Sdl.Graphics;
using WolfSlop.Engine.Sdl.UI;

internal sealed class GameplaySmokeTest(SdlSceneRenderer renderer, SdlUiRenderer ui, HighwaySmokeDriver driver)
    : NativeSmokeTest(renderer, ui)
{
    public override float FrameMilliseconds => 1000f / 30;
    private PlayerPose _wreckPose;

    public override void BeforeFrame(Wolf game, int frames)
    {
        void Activate(string id)
        {
            if (!game.Document.Input.Activate(id))
                throw new InvalidOperationException($"Could not activate {id} from {game.MenuScreen}.");
        }

        switch (frames)
        {
            case 2: Activate("menu-start"); break;
            case 190: Capture("run-absolution"); break;
            case 250:
                if (game.MenuScreen != MenuScreen.Results ||
                    game.Scene.Run?.Result is not { Outcome: RunOutcome.Completed, Absolutions: > 0, BankedMoney: > 0 } result ||
                    !game.Scene.Paused || game.Profile.Current.CompletedRuns != 1 ||
                    game.Profile.Current.Reputation != result.BankedReputation || game.Profile.Current.Money != result.BankedMoney)
                    throw new InvalidOperationException("Expected a completed, scored run banked exactly once.");
                Capture("run-results");
                Activate("results-retry");
                break;
            case 255:
                if (game.Scene.Run is not { Result: null, Seconds: < 1, Rewards.Absolutions: 0 } || game.MenuOpen)
                    throw new InvalidOperationException("Run Again failed to reset the run.");
                game.Pause();
                break;
            case 257: Activate("pause-exit"); break;
            case 259:
                if (game.Scene.Run?.Result?.Outcome != RunOutcome.EarlyExit)
                    throw new InvalidOperationException("Early exit did not settle the second run.");
                Activate("results-main");
                break;
            case 261: Activate("menu-start"); break;
            case 264: game.Scene.Run!.Durability.Impact(null, 85, game.Scene.Run.Seconds); break;
            case 266:
                Capture("run-slight-damage");
                game.Scene.Run!.Durability.Impact(null, 192, game.Scene.Run.Seconds);
                break;
            case 268:
                Capture("run-heavy-damage");
                game.Scene.Run!.Durability.Impact(null, 280, game.Scene.Run.Seconds);
                break;
            case 270:
                if (!game.ShowingWreck || game.MenuOpen || !game.Scene.Paused || game.Scene.Player.Camera.ThirdPerson)
                    throw new InvalidOperationException("The wreck should appear before results in the active camera.");
                _wreckPose = game.Scene.PlayerPose;
                Capture("run-wreck-cockpit");
                break;
            case 310:
                if (!game.ShowingWreck || game.MenuOpen || game.Scene.Player.Camera.ThirdPerson ||
                    game.Scene.PlayerPose != _wreckPose)
                    throw new InvalidOperationException("The wreck should stay put in cockpit view.");
                break;
            case 363:
                if (game.ShowingWreck || game.MenuScreen != MenuScreen.Results ||
                    game.Scene.Run?.Result?.Outcome != RunOutcome.Wrecked)
                    throw new InvalidOperationException("The wreck preview should advance to defeat results.");
                Activate("results-main");
                break;
            case 365: Activate("menu-start"); break;
            case 368:
                game.Scene.Player.Camera.ThirdPerson = true;
                game.Scene.Run!.Durability.Impact(null, 280, game.Scene.Run.Seconds);
                break;
            case 410:
                if (!game.ShowingWreck || game.MenuOpen || !game.Scene.Player.Camera.ThirdPerson)
                    throw new InvalidOperationException("The wreck should stay in chase view.");
                Capture("run-wreck-chase");
                break;
            case 462: Activate("results-main"); break;
            case 464: Activate("menu-free"); break;
        }
        if (!game.MenuOpen) driver.Update(game.Scene);
    }

    public override bool AfterFrame(Wolf game, int frames)
    {
        if (frames < 469) return false;
        if (game.Scene.Run != null || game.Scene.Paused || game.Profile.Current.CompletedRuns != 1)
            throw new InvalidOperationException("Free Drive inherited a run or changed the profile.");
        Console.WriteLine($"PASS: timed run, absolution, donation, retry, early exit, damage, wreck preview and Free Drive ({Driver}).");
        return true;
    }
}
