using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kessleract {
    // Makes a clean image look like it was received by an imperfect sensor
    public static class PreviewEffects {
        // Each channel of the received light gets its own noise and glow
        private class Channels {
            public Func<Color, float>[] Split;
            public Func<float[], Color> Join;
        }

        private static readonly Dictionary<PreviewStyle, Channels> channelsOf = new Dictionary<PreviewStyle, Channels> {
            [PreviewStyle.Radar] = new Channels {
                Split = new Func<Color, float>[] { c => c.grayscale },
                Join = v => Phosphor(v[0])
            },
            [PreviewStyle.OpticalMonochrome] = new Channels {
                Split = new Func<Color, float>[] { c => c.grayscale },
                Join = v => new Color(v[0], v[0], v[0])
            },
            [PreviewStyle.OpticalColor] = new Channels {
                Split = new Func<Color, float>[] { c => c.r, c => c.g, c => c.b },
                Join = v => new Color(v[0], v[1], v[2])
            }
        };

        public static Texture2D Apply(int size, Func<int, int, Color> light, PreviewSettings settings) {
            var channels = channelsOf[settings.Style];
            var random = new System.Random();
            var received = channels.Split
                .Select(channel => Generate(size, (x, y) => channel(light(x, y)) + ExponentialNoise(random, settings.NoiseMean)))
                .ToList();
            // By far the slowest step
            var glowing = received.AsParallel().AsOrdered().Select(signal => WithBloom(signal, settings)).ToList();
            return Texture(size, (x, y) => {
                var scanline = y % 2 == 0 ? 1 : settings.ScanlineBrightness.Value;
                return channels.Join(glowing.Select(signal => Mathf.Clamp01(signal[x, y] * scanline)).ToArray());
            });
        }

        private static Texture2D Texture(int size, Func<int, int, Color> pixel) {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            texture.SetPixels(Enumerable.Range(0, size * size).Select(i => pixel(i % size, i / size)).ToArray());
            texture.Apply();
            return texture;
        }

        private static float[,] Generate(int size, Func<int, int, float> pixel) {
            var image = new float[size, size];
            for (var y = 0; y < size; y++) {
                for (var x = 0; x < size; x++) {
                    image[x, y] = pixel(x, y);
                }
            }
            return image;
        }

        // Bloom as scattering: a share of each pixel's light is spread to its neighbours rather than added, so overall brightness is conserved
        private static float[,] WithBloom(float[,] signal, PreviewSettings settings) {
            var kernel = GaussianKernel(settings.BloomSigmaPixels);
            var scattered = Blurred(Blurred(signal, kernel, 1, 0), kernel, 0, 1);
            var share = settings.BloomStrength;
            return Generate(signal.GetLength(0), (x, y) => (1 - share) * signal[x, y] + share * scattered[x, y]);
        }

        private static float[] GaussianKernel(float sigma) {
            var radius = Mathf.CeilToInt(2 * sigma);
            var weights = Enumerable.Range(-radius, 2 * radius + 1).Select(k => Mathf.Exp(-k * k / (2 * sigma * sigma))).ToArray();
            var total = weights.Sum();
            return weights.Select(w => w / total).ToArray();
        }

        private static float[,] Blurred(float[,] image, float[] kernel, int dx, int dy) {
            var radius = kernel.Length / 2;
            // A plain loop, as this runs over a million times per image
            return Generate(image.GetLength(0), (x, y) => {
                var sum = 0f;
                for (var k = -radius; k <= radius; k++) {
                    sum += kernel[k + radius] * PixelOrBlack(image, x + k * dx, y + k * dy);
                }
                return sum;
            });
        }

        private static float PixelOrBlack(float[,] image, int x, int y) {
            var size = image.GetLength(0);
            return x >= 0 && x < size && y >= 0 && y < size ? image[x, y] : 0;
        }

        // Usually faint, with rare strong peaks
        private static float ExponentialNoise(System.Random random, float mean) {
            return -mean * Mathf.Log(1 - (float)random.NextDouble());
        }

        private static Color Phosphor(float v) {
            return new Color(
                Mathf.Clamp01(v * 2 - 1.2f) * 0.8f,
                Mathf.Clamp01(v * 1.4f),
                Mathf.Clamp01(v * 1.6f - 0.9f) * 0.6f
            );
        }
    }
}
