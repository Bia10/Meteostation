using System.Threading.Channels;
using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Pipeline;

public sealed class WeatherReadingEventBus : IDisposable
{
    private const int ReadingBufferCapacity = 1_024;
    private const int SubscriberBufferCapacity = 1;

    private readonly object _gate = new();
    private readonly Channel<ProcessedWeatherReading> _readings = Channel.CreateBounded<ProcessedWeatherReading>(
        new BoundedChannelOptions(ReadingBufferCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = false,
            SingleWriter = false,
        }
    );
    private readonly HashSet<Channel<ProcessedWeatherReading>> _subscribers = [];
    private bool _disposed;

    public ChannelReader<ProcessedWeatherReading> Readings => _readings.Reader;

    public WeatherReadingSubscription Subscribe()
    {
        var channel = Channel.CreateBounded<ProcessedWeatherReading>(
            new BoundedChannelOptions(SubscriberBufferCapacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false,
            }
        );

        lock (_gate)
        {
            if (_disposed)
            {
                channel.Writer.TryComplete();
            }
            else
            {
                _subscribers.Add(channel);
            }
        }

        return new WeatherReadingSubscription(channel.Reader, () => Unsubscribe(channel));
    }

    public bool Publish(in ProcessedWeatherReading reading)
    {
        bool published = _readings.Writer.TryWrite(reading);

        Channel<ProcessedWeatherReading>[] subscribers;
        lock (_gate)
        {
            if (_disposed)
            {
                return published;
            }

            subscribers = [.. _subscribers];
        }

        for (int subscriberIndex = 0; subscriberIndex < subscribers.Length; subscriberIndex++)
        {
            subscribers[subscriberIndex].Writer.TryWrite(reading);
        }

        return published;
    }

    public void Dispose()
    {
        Channel<ProcessedWeatherReading>[] subscribers;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            subscribers = [.. _subscribers];
            _subscribers.Clear();
        }

        _readings.Writer.TryComplete();
        for (int subscriberIndex = 0; subscriberIndex < subscribers.Length; subscriberIndex++)
        {
            subscribers[subscriberIndex].Writer.TryComplete();
        }
    }

    private void Unsubscribe(Channel<ProcessedWeatherReading> channel)
    {
        lock (_gate)
        {
            _subscribers.Remove(channel);
        }

        channel.Writer.TryComplete();
    }

    public sealed class WeatherReadingSubscription(ChannelReader<ProcessedWeatherReading> reader, Action unsubscribe)
        : IDisposable
    {
        private int _disposed;

        public ChannelReader<ProcessedWeatherReading> Reader { get; } = reader;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                unsubscribe();
            }
        }
    }
}
