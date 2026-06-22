using System.Buffers;
using System.Text;

namespace MeteoStation.Host;

internal static class Utf8StreamWriter
{
    public static ValueTask WriteAsync(Stream output, string value, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(value);

        return value.Length == 0 ? ValueTask.CompletedTask : WriteCoreAsync(output, value, cancellationToken);
    }

    private static async ValueTask WriteCoreAsync(Stream output, string value, CancellationToken cancellationToken)
    {
        int byteCount = Encoding.UTF8.GetByteCount(value);
        byte[] rented = ArrayPool<byte>.Shared.Rent(byteCount);
        try
        {
            int bytesWritten = Encoding.UTF8.GetBytes(value.AsSpan(), rented);
            await output.WriteAsync(rented.AsMemory(0, bytesWritten), cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }
}
