using System.ComponentModel.DataAnnotations;
using System.Numerics;
using System.Text.Json;
using RaceImperialis.Audio;
using RaceImperialis.Game;
using WolfSlop.Engine.Graphics;
using WolfSlop.Engine.UI;

internal static class MenuAndAudioChecks
{
    public static async Task<int> RunAsync()
    {
        var count = 0;
        void Check(bool value, string message) { count++; if (!value) throw new Exception(message); }
        void Near(float value, float expected, string message) => Check(MathF.Abs(value - expected) < .001f, message);

        var directory = Path.Combine(Path.GetTempPath(), "race-menu-audio-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            // Audio preferences persistence & validation
            var audioPath = Path.Combine(directory, "audio.json");
            var baseSound = new SoundSettings { Volume = 1, MusicVolume = .15f, Sfx = new() { Volume = .9f } };
            var audioPrefs = new AudioPreferences(baseSound, audioPath);
            var draft = AudioOptions.From(audioPrefs.Current);
            Near(draft.MasterVolume, 1, "AudioOptions did not read master volume.");
            Near(draft.MusicVolume, .15f, "AudioOptions did not read music volume.");
            Near(draft.SfxVolume, .9f, "AudioOptions did not read SFX volume.");

            draft.MasterVolume = .7f;
            draft.MusicVolume = .45f;
            draft.SfxVolume = .3f;
            audioPrefs.Apply(draft);
            await audioPrefs.SaveAsync();

            var restoredAudio = new AudioPreferences(baseSound, audioPath);
            await restoredAudio.LoadAsync();
            Near(restoredAudio.Current.Volume, .7f, "Saved master volume was lost.");
            Near(restoredAudio.Current.MusicVolume, .45f, "Saved music volume was lost.");
            Near(restoredAudio.Current.Sfx.Volume, .3f, "Saved SFX volume was lost.");
            Near(audioPrefs.Defaults.MusicVolume, .15f, "Audio defaults changed after applying preferences.");

            foreach (var invalidate in new Action<AudioOptions>[] {
                value => value.MasterVolume = -0.1f, value => value.MasterVolume = 1.2f,
                value => value.MusicVolume = float.NaN, value => value.SfxVolume = float.PositiveInfinity })
            {
                var invalid = AudioOptions.From(audioPrefs.Current);
                invalidate(invalid);
                try { invalid.ApplyTo(baseSound); throw new Exception("Invalid audio draft was accepted."); }
                catch (ValidationException) { count++; }
            }

            await File.WriteAllTextAsync(audioPath, "not json");
            await audioPrefs.LoadAsync();
            Near(audioPrefs.Current.Volume, .7f, "Malformed audio.json overwrote active audio settings.");

            // NativeMenu navigation, options submenus, pause flow, and old pause/hint removal
            var graphicsPath = Path.Combine(directory, "graphics.json");
            var rendererSettings = new RendererSettings(1280, 720, 60);
            var graphicsPrefs = new GraphicsPreferences(rendererSettings, graphicsPath);
            using var hud = new ExampleHud();
            Check(hud.Document.Find("pause") == null, "Old pause status banner must be removed from ExampleHud.");

            var started = 0; var continued = 0; var restarted = 0; var exitedToMain = 0; var exitedApp = 0;
            var graphicsApplied = 0;
            SoundSettings? lastAppliedAudio = null;

            var menu = new NativeMenu(
                hud.Document,
                rendererSettings,
                graphicsPrefs,
                audioPrefs,
                onStart: () => started++,
                onContinue: () => continued++,
                onRestart: () => restarted++,
                onExitToMainMenu: () => exitedToMain++,
                onExitApp: () => exitedApp++,
                applyGraphics: next => { rendererSettings.Apply(next); graphicsApplied++; },
                applyAudio: next => lastAppliedAudio = next,
                initialScreen: MenuScreen.Main);

            Check(hud.Document.Find("options") == null, "Old top-right options/restart panel must be removed.");
            Check(menu.Screen == MenuScreen.Main && menu.IsOpen && menu.IsMainMenuFlow, "Game must launch to the main menu.");
            Check(hud.Document.Find("menu-main-bg")?.Visible == true && hud.Document.Find("menu-pause-bg")?.Visible == false,
                "Main menu must show main background artwork and hide pause backdrop.");
            Check(hud.Document.Find("driving-controls")?.Visible == false, "Driving controls hint must stay hidden in menus.");

            menu.UpdateViewport(new(1280, 720));
            hud.Document.BuildFrame(new(1280, 720));

            // Escape on Main stays on Main
            menu.HandleEscape();
            Check(menu.Screen == MenuScreen.Main, "Escape on the main menu must not leave the main menu.");

            // Main -> Options -> Graphics -> Cancel -> Options -> Music & Sound -> Live slider + Cancel reverts
            Check(hud.Document.Input.Activate("menu-options"), "Main menu Options button could not be activated.");
            Check(menu.Screen == MenuScreen.Options && menu.IsMainMenuFlow, "Options from main menu must keep main menu flow.");
            Check(hud.Document.Input.Activate("options-graphics"), "Options Graphics button could not be activated.");
            Check(menu.Screen == MenuScreen.Graphics, "Graphics submenu did not open.");
            Check(hud.Document.Input.Activate("graphics-cancel"), "Graphics Cancel button could not be activated.");
            Check(menu.Screen == MenuScreen.Options, "Graphics Cancel must return to Options.");

            Check(hud.Document.Input.Activate("options-audio"), "Options Music & Sound button could not be activated.");
            Check(menu.Screen == MenuScreen.Audio, "Music & Sound submenu did not open.");
            var musicSlider = (UiSlider)hud.Document.Find("audio-music-slider")!;
            musicSlider.Value = 0.85f;
            Near(lastAppliedAudio!.MusicVolume, .85f, "Music slider did not preview live volume.");
            Near(audioPrefs.Current.MusicVolume, .45f, "A live preview changed the committed audio preferences.");
            Check(hud.Document.Input.Activate("audio-cancel"), "Audio Cancel button could not be activated.");
            Check(menu.Screen == MenuScreen.Options, "Audio Cancel must return to Options.");
            Near(audioPrefs.Current.MusicVolume, .45f, "Audio Cancel did not revert live previewed volume.");

            // Audio Apply persists changes
            Check(hud.Document.Input.Activate("options-audio"), "Music & Sound submenu did not reopen.");
            ((UiSlider)hud.Document.Find("audio-sfx-slider")!).Value = 0.6f;
            Check(hud.Document.Input.Activate("audio-apply"), "Audio Apply button could not be activated.");
            Check(menu.Screen == MenuScreen.Options, "Audio Apply must return to Options.");
            Near(audioPrefs.Current.Sfx.Volume, .6f, "Audio Apply did not update active SFX volume.");
            var savedAudio = JsonSerializer.Deserialize<AudioOptions>(await File.ReadAllTextAsync(audioPath), JsonSerializerOptions.Web)!;
            Near(savedAudio.SfxVolume, .6f, "Audio Apply did not persist audio.json.");

            // A directory at the file path makes replacement fail without depending on filesystem permissions.
            File.Move(audioPath, audioPath + ".backup");
            Directory.CreateDirectory(audioPath);
            menu.OpenAudio();
            musicSlider.Value = .8f;
            Check(hud.Document.Input.Activate("audio-apply") && menu.Screen == MenuScreen.Audio &&
                hud.Document.Find("audio-error")?.Visible == true, "Failed audio save did not keep its draft and error visible.");
            Near(audioPrefs.Current.MusicVolume, .45f, "Failed audio save committed a previewed volume.");
            menu.HandleEscape();
            Near(lastAppliedAudio!.MusicVolume, .45f, "Cancel did not restore playback after a failed audio save.");
            Directory.Delete(audioPath);
            File.Move(audioPath + ".backup", audioPath);

            Check(hud.Document.Input.Activate("options-back"), "Options Back button could not be activated.");
            Check(menu.Screen == MenuScreen.Main, "Options Back from main menu must return to main menu.");

            // Main -> Start -> Playing
            Check(hud.Document.Input.Activate("menu-start"), "Main menu Start button could not be activated.");
            Check(menu.Screen == MenuScreen.None && !menu.IsOpen && started == 1, "Start did not close main menu and start game.");
            Check(hud.Document.Find("driving-controls")?.Visible == true, "Driving controls hint should show during gameplay.");

            // Playing -> Esc -> Pause Menu -> Options -> Graphics -> Apply -> Esc -> Esc (resumes)
            menu.HandleEscape();
            Check(menu.Screen == MenuScreen.Pause && menu.IsPauseFlow, "Escape during gameplay did not open pause menu.");
            Check(hud.Document.Find("menu-pause-bg")?.Visible == true && hud.Document.Find("menu-main-bg")?.Visible == false,
                "Pause menu must show blurred game backdrop and hide main menu artwork.");

            Check(hud.Document.Input.Activate("pause-options"), "Pause Options button could not be activated.");
            Check(menu.Screen == MenuScreen.Options && menu.IsPauseFlow, "Options from pause menu must keep pause backdrop.");
            Check(hud.Document.Input.Activate("options-graphics"), "Graphics from pause options did not open.");
            Check(hud.Document.Input.Activate("graphics-apply"), "Graphics Apply button did not activate.");
            Check(graphicsApplied == 1 && menu.Screen == MenuScreen.Options, "Graphics Apply did not apply settings and return to Options.");
            menu.HandleEscape();
            Check(menu.Screen == MenuScreen.Pause, "Escape from pause Options must return to Pause menu.");
            menu.HandleEscape();
            Check(menu.Screen == MenuScreen.None && continued == 1, "Escape on Pause menu must resume the game.");

            var previousResolution = (rendererSettings.Width, rendererSettings.Height);
            File.Delete(graphicsPath);
            Directory.CreateDirectory(graphicsPath);
            menu.OpenOptions(MenuScreen.Pause);
            menu.OpenGraphics();
            Check(hud.Document.Input.Activate("graphics-resolution") && hud.Document.Input.Activate("graphics-apply") &&
                menu.Screen == MenuScreen.Graphics && hud.Document.Find("graphics-error")?.Visible == true,
                "Failed graphics save did not keep its draft and error visible.");
            Check((rendererSettings.Width, rendererSettings.Height) == previousResolution,
                "Failed graphics save left the new resolution active.");

            // Pause -> Continue / Restart / Exit to main menu / Main Exit
            menu.ShowPauseMenu();
            Check(hud.Document.Input.Activate("pause-continue"), "Pause Continue button did not activate.");
            Check(menu.Screen == MenuScreen.None && continued == 2, "Continue did not resume gameplay.");

            menu.ShowPauseMenu();
            Check(hud.Document.Input.Activate("pause-restart"), "Pause Restart button did not activate.");
            Check(menu.Screen == MenuScreen.None && restarted == 1, "Restart did not close pause menu and trigger restart.");

            menu.ShowPauseMenu();
            Check(hud.Document.Input.Activate("pause-exit"), "Pause Exit button did not activate.");
            Check(menu.Screen == MenuScreen.Main && exitedToMain == 1, "Pause Exit must return to the main menu.");

            Check(hud.Document.Input.Activate("menu-exit"), "Main menu Exit button did not activate.");
            Check(exitedApp == 1, "Main menu Exit must trigger application quit.");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
        return count;
    }
}
