
var root = new DirectoryInfo(AppContext.BaseDirectory);
while (root != null && !File.Exists(Path.Combine(root.FullName, "RaceImperialis.slnx"))) root = root.Parent;
if (root == null) throw new DirectoryNotFoundException("Could not find the Race Imperialis repository root.");
var checks = await RacingProjectChecks.RunAsync(root.FullName);
checks += await GeneratedHighwayChecks.RunAsync(root.FullName);
checks += await HighwayTrafficChecks.RunAsync(root.FullName);
checks += await GraphicsOptionsChecks.RunAsync();
checks += await MenuAndAudioChecks.RunAsync();
checks += NativeRuntimeChecks.Run(root.FullName);
Console.WriteLine($"PASS: {checks} Race Imperialis assertions (assets, countdown, driving, highway streaming and traffic, menus, pause, restart, finishing, and graphics/audio preferences).");
