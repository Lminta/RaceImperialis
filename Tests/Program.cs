
var root = new DirectoryInfo(AppContext.BaseDirectory);
while (root != null && !File.Exists(Path.Combine(root.FullName, "RaceImperialis.slnx"))) root = root.Parent;
if (root == null) throw new DirectoryNotFoundException("Could not find the Race Imperialis repository root.");
var checks = await GeneratedHighwayChecks.RunAsync(root.FullName);
checks += await DayCycleChecks.RunAsync(root.FullName);
checks += await HighwayTrafficChecks.RunAsync(root.FullName);
checks += await GameplayChecks.RunAsync(root.FullName);
checks += await GraphicsOptionsChecks.RunAsync();
checks += await MenuAndAudioChecks.RunAsync();
checks += SoundEffectsChecks.Run();
checks += NativeRuntimeChecks.Run(root.FullName);
Console.WriteLine($"PASS: {checks} Race Imperialis assertions (assets, driving, highway streaming and traffic, timed runs, rewards, profiles, menus, pause, restart, and graphics/audio preferences).");
