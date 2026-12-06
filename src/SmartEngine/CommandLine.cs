using System.Globalization;

namespace SmartEngine;

/// <summary>
/// Reads the value that follows an option on the command line. Every method takes the index of the
/// option itself and advances it past the value. Failures throw <see cref="ArgumentException"/> or
/// <see cref="FormatException"/> with a message fit to show the user.
/// </summary>
public static class CommandLine
{
    public static string Value(string[] args, ref int index)
    {
        if (index + 1 >= args.Length)
        {
            throw new ArgumentException($"Missing value for '{args[index]}'.");
        }

        return args[++index];
    }

    public static int Int(string[] args, ref int index)
    {
        string option = args[index];
        string value = Value(args, ref index);
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result))
        {
            throw new FormatException($"'{value}' is not a valid whole number for '{option}'.");
        }

        return result;
    }

    public static float Float(string[] args, ref int index)
    {
        string option = args[index];
        string value = Value(args, ref index);
        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float result) || !float.IsFinite(result))
        {
            throw new FormatException($"'{value}' is not a valid number for '{option}'.");
        }

        return result;
    }
}
