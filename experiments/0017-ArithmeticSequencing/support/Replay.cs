using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Weightless;

internal static class Replay
{
    internal const string Lab = "experiments/0017-ArithmeticSequencing";
    internal const string Parent = "7a4e9a80a5a7b9aaefc9baccfcd7baa3caf24faf";
    internal const string Host = ".NET 10 with the Weightless packed v1 interpreter and 0007/v3 run codec.";
    internal const string Observation = "Returned Int32 or exception type. No stdout, effects or caller-owned writes.";
    internal static int SequenceSupportBytes => checked((int)new FileInfo(Lab + "/support/SequenceCodec.cs").Length);

    internal static int Run(string[] args, int version, string claim, Action<string> save, Func<string, LabFinding> check)
    {
        if (args is ["--replay-images", var directory])
        {
            LabFinding finding;
            try { finding = check(directory); }
            catch (InvalidDataException error)
            {
                finding = new LabFinding(claim, "failed", false, new { error = error.Message });
            }
            Console.WriteLine(JsonSerializer.Serialize(finding, JsonSerializerOptions.Web));
            return 0;
        }

        return LabRun.Run(args, "arithmetic-sequencing", version, (_, staging) =>
        {
            save(staging);
            var start = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true
            };
            start.ArgumentList.Add(Assembly.GetEntryAssembly()!.Location);
            start.ArgumentList.Add("--replay-images");
            start.ArgumentList.Add(Path.GetFullPath(staging));
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Unable to start replay.");
            var json = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
                return new LabFinding(claim, "failed", false, new { replayExitCode = process.ExitCode });
            return JsonSerializer.Deserialize<LabFinding>(json, JsonSerializerOptions.Web)
                ?? throw new InvalidDataException("The replay process did not return a finding.");
        });
    }

    internal static Sequence ReopenSequence(string directory, string image, Sequence expected)
    {
        var bytes = File.ReadAllBytes(Path.Combine(directory, image));
        var decoded = SequenceCodec.Decode(bytes);
        RequireSequence(expected, decoded, image);
        GraphValidation.Require(bytes.AsSpan().SequenceEqual(SequenceCodec.Encode(decoded)), $"Changed bytes for {image}.");
        return decoded;
    }

    internal static void RequireSequence(Sequence expected, Sequence actual, string name) =>
        GraphValidation.Require(expected.Policy == actual.Policy && expected.Operations.SequenceEqual(actual.Operations),
            $"Incorrect ordered reconstruction for {name}.");

    internal static Image ImageAt(string directory, string name)
    {
        var bytes = File.ReadAllBytes(Path.Combine(directory, name));
        return new Image(name, bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    internal static Rejection Reject(string probe, byte[] bytes, Action<byte[]> decode)
    {
        try { decode(bytes); }
        catch (InvalidDataException) { return new Rejection(probe, Convert.ToHexString(bytes), true); }
        return new Rejection(probe, Convert.ToHexString(bytes), false);
    }
}

internal sealed record Rejection(string Probe, string Hex, bool Rejected);
internal sealed record Image(string Name, int Bytes, string Sha256);
internal sealed record SizeComparison(int BaselineBytes, int CandidateBytes)
{
    public int BytesSaved => BaselineBytes - CandidateBytes;
    public double PercentSaved => Math.Round(100d * BytesSaved / BaselineBytes, 2);
    public string Change => BytesSaved > 0 ? "shrink" : BytesSaved < 0 ? "growth" : "tie";
}
