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
    private Channel<ProcessedWeatherReading>[] _subscribers = [];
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
                var subscribers = new Channel<ProcessedWeatherReading>[_subscribers.Length + 1];
                Array.Copy(_subscribers, subscribers, _subscribers.Length);
                subscribers[^1] = channel;
                Volatile.Write(ref _subscribers, subscribers);
            }
        }

        return new WeatherReadingSubscription(this, channel);
    }

    public bool Publish(in ProcessedWeatherReading reading)
    {
        bool published = _readings.Writer.TryWrite(reading);

        var subscribers = Volatile.Read(ref _subscribers);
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
            subscribers = _subscribers;
            Volatile.Write(ref _subscribers, []);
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
            int channelIndex = Array.IndexOf(_subscribers, channel);
            if (channelIndex < 0)
            {
                return;
            }

            if (_subscribers.Length == 1)
            {
                Volatile.Write(ref _subscribers, []);
            }
            else
            {
                var subscribers = new Channel<ProcessedWeatherReading>[_subscribers.Length - 1];
                if (channelIndex > 0)
                {
                    Array.Copy(_subscribers, 0, subscribers, 0, channelIndex);
                }

                int remainingCount = _subscribers.Length - channelIndex - 1;
                if (remainingCount > 0)
                {
                    Array.Copy(_subscribers, channelIndex + 1, subscribers, channelIndex, remainingCount);
                }

                Volatile.Write(ref _subscribers, subscribers);
            }
        }

        channel.Writer.TryComplete();
    }

    public sealed class WeatherReadingSubscription(
        WeatherReadingEventBus owner,
        Channel<ProcessedWeatherReading> channel
    ) : IDisposable
    {
        private int _disposed;

        public ChannelReader<ProcessedWeatherReading> Reader { get; } = channel.Reader;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Unsubscribe(channel);
            }
        }
    }
}
