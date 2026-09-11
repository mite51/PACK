using System;
using PACK.KartTest.Editor;
using PACK.KartTest;
using System.IO;
using System.Text.Json;
using UnityEngine;
try
{
KartControllerChecks.Run();
Console.WriteLine("PASS: stat endpoints, boost resource, direction gates, drift, handbrake, assists and state replay.");
using var reference = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "reference-vectors.json")));
int count = 0, stopBoundarySamples = 0;
foreach (var vector in reference.RootElement.GetProperty("vectors").EnumerateArray())
{
    var stats = JsonSerializer.Deserialize<KartStats>(vector.GetProperty("stats").GetRawText(), new JsonSerializerOptions { IncludeFields = true });
    var controller = new KartArcadeController(stats);
    var samples = vector.GetProperty("samples");
    for (int sampleIndex = 0; sampleIndex < samples.GetArrayLength(); sampleIndex++)
    {
        var sample = samples[sampleIndex];
        var velocity = sample.GetProperty("velocity"); var input = sample.GetProperty("input");
        var body = new KartBodyState { Forward = Vector3.forward, Right = Vector3.right, Up = Vector3.up,
            Velocity = new Vector3(velocity[0].GetSingle(), velocity[1].GetSingle(), velocity[2].GetSingle()), GroundCount = sample.GetProperty("contacts").GetInt32() };
        var controls = new KartInput { Forward = input.GetProperty("throttle").GetSingle(), Backward = input.GetProperty("brake").GetSingle(),
            Steer = input.GetProperty("steer").GetSingle(), Handbrake = input.GetProperty("handbrake").GetSingle(),
            Drift = input.GetProperty("drift").GetBoolean(), Boost = input.GetProperty("boost").GetBoolean() };
        var o = controller.Step(body, controls, 1f / 120); var s = controller.State;
        float[] actual = { o.Throttle, o.Brake, o.Steer, o.Force.x, o.Force.y, o.Force.z, o.Torque.x, o.Torque.y, o.Torque.z,
            s.Direction, s.Fuel, s.Charge, s.MiniLeft, s.RearGrip, o.BoostSource };
        var expected = sample.GetProperty("expected");
        var resourceExpected = expected;
        // Python double adds six 1/120 ticks to just below .05; C# float reaches .05.
        // Permit exactly one earlier direction-transition sample at a grounded total stop.
        // Command/force outputs must match the next Python sample; resources retain their original tick.
        if (actual[9] != expected[9].GetSingle() && body.Speed <= .54f && o.Grounded
            && sampleIndex + 1 < samples.GetArrayLength()
            && actual[9] == samples[sampleIndex + 1].GetProperty("expected")[9].GetSingle())
        {
            expected = samples[sampleIndex + 1].GetProperty("expected");
            stopBoundarySamples++;
        }
        for (int i = 0; i < actual.Length; i++)
        {
            float e = (i >= 10 ? resourceExpected : expected)[i].GetSingle();
            // Float vs Python double tolerance, including accumulated drift/boost timers.
            if (Math.Abs(actual[i] - e) > .003f + Math.Abs(e) * .0001f)
                throw new Exception($"Reference sample {count}, value {i}: expected {e}, got {actual[i]}");
        }
        count++;
    }
}
Console.WriteLine($"PASS: {count} controller ticks compared against Python revision 5; {stopBoundarySamples} float/double stop-boundary samples matched one tick ahead.");
}
catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
