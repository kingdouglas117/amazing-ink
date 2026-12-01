using SkiaSharp;

namespace ScreenDraw.Services;

public sealed record GifFrame(SKBitmap Bitmap, int DurationMs);

/// <summary>
/// Decodes animated GIF / WebP byte arrays into composited SKBitmap frames using SkiaSharp's SKCodec.
/// </summary>
public sealed class AnimatedGifAsset : IDisposable
{
    public IReadOnlyList<GifFrame> Frames { get; }
    public byte[] RawBytes { get; }
    public int Width { get; }
    public int Height { get; }

    private AnimatedGifAsset(byte[] rawBytes, List<GifFrame> frames, int width, int height)
    {
        RawBytes = rawBytes;
        Frames = frames;
        Width = width;
        Height = height;
    }

    public static AnimatedGifAsset? Decode(byte[] rawBytes)
    {
        if (rawBytes == null || rawBytes.Length == 0)
            return null;

        try
        {
            using var data = SKData.CreateCopy(rawBytes);
            using var codec = SKCodec.Create(data);
            if (codec == null)
            {
                var single = SKBitmap.Decode(rawBytes);
                if (single == null) return null;
                return new AnimatedGifAsset(rawBytes, [new GifFrame(single, 100)], single.Width, single.Height);
            }

            var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            int frameCount = codec.FrameCount;
            var frames = new List<GifFrame>(Math.Max(1, frameCount));

            if (frameCount <= 1)
            {
                var bmp = new SKBitmap(info);
                codec.GetPixels(info, bmp.GetPixels());
                frames.Add(new GifFrame(bmp, 100));
                return new AnimatedGifAsset(rawBytes, frames, info.Width, info.Height);
            }

            var frameInfos = codec.FrameInfo;
            // Cap frames to keep memory bounded on huge GIFs
            int maxFrames = Math.Min(frameCount, 120);
            for (int i = 0; i < maxFrames; i++)
            {
                var bmp = new SKBitmap(info);
                var opts = new SKCodecOptions(i);
                var res = codec.GetPixels(info, bmp.GetPixels(), opts);
                if (res != SKCodecResult.Success && res != SKCodecResult.IncompleteInput)
                {
                    bmp.Dispose();
                    continue;
                }

                int dur = (i < frameInfos.Length && frameInfos[i].Duration > 0)
                    ? frameInfos[i].Duration
                    : 80;
                dur = Math.Clamp(dur, 20, 1000);
                frames.Add(new GifFrame(bmp, dur));
            }

            if (frames.Count == 0)
                return null;

            return new AnimatedGifAsset(rawBytes, frames, info.Width, info.Height);
        }
        catch
        {
            return null;
        }
    }

    public SKBitmap GetFrameAtElapsedMs(long elapsedMs)
    {
        if (Frames.Count <= 1)
            return Frames[0].Bitmap;

        long total = 0;
        for (int i = 0; i < Frames.Count; i++)
            total += Frames[i].DurationMs;

        if (total <= 0)
            return Frames[0].Bitmap;

        long t = elapsedMs % total;
        long acc = 0;
        for (int i = 0; i < Frames.Count; i++)
        {
            acc += Frames[i].DurationMs;
            if (t < acc)
                return Frames[i].Bitmap;
        }
        return Frames[0].Bitmap;
    }

    public void Dispose()
    {
        foreach (var f in Frames)
        {
            f.Bitmap.Dispose();
        }
    }
}
