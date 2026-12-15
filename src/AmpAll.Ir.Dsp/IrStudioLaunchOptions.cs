namespace AmpAll.Ir.Dsp;

/// <summary>
/// Strict command-line contract for launching IR Studio from another AmpAll component.
/// This only carries a local file path; it does not open devices or touch hardware.
/// </summary>
public sealed record IrStudioLaunchOptions(string? PresetFilePath)
{
    public static IrStudioLaunchOptions Parse(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.Count == 0)
            return new IrStudioLaunchOptions((string?)null);

        string? presetPath = null;
        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            if (argument.StartsWith("--preset-file=", StringComparison.Ordinal))
            {
                if (presetPath is not null)
                    throw new ArgumentException("The --preset-file option may be specified only once.", nameof(arguments));
                presetPath = argument["--preset-file=".Length..];
            }
            else if (argument.Equals("--preset-file", StringComparison.Ordinal))
            {
                if (presetPath is not null)
                    throw new ArgumentException("The --preset-file option may be specified only once.", nameof(arguments));
                if (++index >= arguments.Count)
                    throw new ArgumentException("The --preset-file option requires a path.", nameof(arguments));
                presetPath = arguments[index];
            }
            else
            {
                throw new ArgumentException($"Unknown IR Studio launch argument: {argument}.", nameof(arguments));
            }

            if (string.IsNullOrWhiteSpace(presetPath) || presetPath.StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("The --preset-file option requires a valid path.", nameof(arguments));
        }

        return new IrStudioLaunchOptions(Path.GetFullPath(presetPath!));
    }
}
