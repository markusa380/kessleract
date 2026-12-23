using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kessleract {
    public class RadarPreview : IDisposable {
        private class MeshDraw {
            public Mesh Mesh;
            public Matrix4x4 Matrix;
            public bool IsBaked;
        }

        private static Material facingMaterial;

        private readonly Vessel vessel;
        private readonly List<MeshDraw> allDraws;

        public class Image {
            public Texture2D Texture;
            // Null if the vessel is out of sight
            public float? CrossSectionSquareMeters;
        }

        private class Frame {
            public Matrix4x4 Look;
            public Vector3 Min;
            public Vector3 Max;

            public float Span => Mathf.Max(Max.x - Min.x, Max.y - Min.y);
        }

        public RadarPreview(Vessel vessel) {
            this.vessel = vessel;
            allDraws = VesselMeshDraws(vessel);
        }

        public void Dispose() {
            foreach (var draw in allDraws.Where(d => d.IsBaked)) {
                UnityEngine.Object.Destroy(draw.Mesh);
            }
        }

        public static Image Nothing(double distanceMeters, RadarPreviewSettings settings) {
            var size = settings.ResolutionAt(distanceMeters);
            return new Image { Texture = Stylize(new float[size, size], settings) };
        }

        public Image Render(Vector3 lineOfSight, Vector3 up, RadarPreviewSettings settings) {
            // Meshes generated for a loaded vessel, such as fairings, disappear when it is unloaded
            var draws = allDraws.Where(d => d.Mesh != null).ToList();
            if (draws.Count == 0) {
                return Nothing(lineOfSight.magnitude, settings);
            }
            var toVessel = Quaternion.Inverse(vessel.transform.rotation);
            var frame = FrameOf(draws, toVessel * lineOfSight.normalized, toVessel * up);
            var halfExtent = HalfExtent(frame, settings.ClampedMarginFraction);
            var size = settings.ResolutionAt(lineOfSight.magnitude, 2 * halfExtent);
            var facing = RenderFacing(draws, frame, halfExtent, size);
            var pixelSize = 2 * halfExtent / size;
            var litPixels = facing.Cast<float?>().Count(f => f.HasValue);
            var returns = Generate(size, (x, y) => facing[x, y] is float f ? settings.MinimumReturn + (settings.MaximumReturn - settings.MinimumReturn) * f * f : 0);
            return new Image { Texture = Stylize(returns, settings), CrossSectionSquareMeters = litPixels * pixelSize * pixelSize };
        }

        private static List<MeshDraw> VesselMeshDraws(Vessel vessel) {
            var stopwatch = Stopwatch.StartNew();
            var draws = vessel.loaded
                ? vessel.parts.SelectMany(part => MeshDraws(part, vessel.transform.worldToLocalMatrix)).ToList()
                : vessel.protoVessel.protoPartSnapshots.SelectMany(snapshot => PosedPart.With(snapshot, part => MeshDraws(part, Matrix4x4.identity))).ToList();
            Log.Info($"Collected {draws.Count} meshes of {vessel.vesselName} for the radar preview in {stopwatch.ElapsedMilliseconds} ms");
            return draws;
        }

        private static List<MeshDraw> MeshDraws(Part part, Matrix4x4 worldToVessel) {
            // Parts are nested in their parent part, so only the part's own model is searched
            var model = part.transform.Find("model") ?? part.transform;
            var staticMeshes = model.GetComponentsInChildren<MeshFilter>()
                .Where(filter => filter.sharedMesh != null && IsRendered(filter.GetComponent<Renderer>()))
                .Select(filter => new MeshDraw { Mesh = filter.sharedMesh, Matrix = worldToVessel * filter.transform.localToWorldMatrix });
            var skinnedMeshes = model.GetComponentsInChildren<SkinnedMeshRenderer>()
                .Where(renderer => renderer.sharedMesh != null && IsRendered(renderer))
                .Select(renderer => BakedMeshDraw(renderer, worldToVessel));
            return staticMeshes.Concat(skinnedMeshes).ToList();
        }

        private static bool IsRendered(Renderer renderer) {
            return renderer != null && renderer.enabled;
        }

        // Baked vertices already include the renderer's scale
        private static MeshDraw BakedMeshDraw(SkinnedMeshRenderer renderer, Matrix4x4 worldToVessel) {
            var mesh = new Mesh();
            renderer.BakeMesh(mesh);
            mesh.RecalculateBounds();
            var unscaled = Matrix4x4.TRS(renderer.transform.position, renderer.transform.rotation, Vector3.one);
            return new MeshDraw { Mesh = mesh, Matrix = worldToVessel * unscaled, IsBaked = true };
        }

        private static Frame FrameOf(List<MeshDraw> draws, Vector3 viewDirection, Vector3 up) {
            var look = Matrix4x4.Rotate(Quaternion.Inverse(Quaternion.LookRotation(viewDirection, up)));
            var corners = draws.SelectMany(d => Corners(d.Mesh.bounds).Select(c => look.MultiplyPoint3x4(d.Matrix.MultiplyPoint3x4(c)))).ToList();
            return new Frame { Look = look, Min = corners.Aggregate(Vector3.Min), Max = corners.Aggregate(Vector3.Max) };
        }

        private static float HalfExtent(Frame frame, float marginFraction) {
            return Mathf.Max(frame.Span, 0.1f) / 2 / (1 - 2 * marginFraction);
        }

        // How directly the nearest surface faces the radar per pixel, from 0 to 1; null where nothing was hit
        private static float?[,] RenderFacing(List<MeshDraw> draws, Frame frame, float halfExtent, int size) {
            var centre = (frame.Min + frame.Max) / 2;
            var halfDepth = (frame.Max.z - frame.Min.z) / 2 + 1;

            var view = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.Translate(-centre) * frame.Look;
            var projection = Matrix4x4.Ortho(-halfExtent, halfExtent, -halfExtent, halfExtent, -halfDepth, halfDepth);

            var material = FacingMaterial();
            var target = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32);
            var commands = new CommandBuffer { name = "Kessleract radar preview" };
            commands.SetRenderTarget(target);
            commands.ClearRenderTarget(true, true, Color.clear);
            commands.SetViewProjectionMatrices(view, projection);
            foreach (var draw in draws) {
                for (var submesh = 0; submesh < draw.Mesh.subMeshCount; submesh++) {
                    commands.DrawMesh(draw.Mesh, draw.Matrix, material, submesh);
                }
            }
            Graphics.ExecuteCommandBuffer(commands);
            commands.Release();

            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var readback = new Texture2D(size, size, TextureFormat.RGBA32, false);
            readback.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);

            var pixels = readback.GetPixels();
            UnityEngine.Object.Destroy(readback);
            var facing = new float?[size, size];
            for (var y = 0; y < size; y++) {
                for (var x = 0; x < size; x++) {
                    facing[x, y] = DecodeFacing(pixels[y * size + x]);
                }
            }
            return facing;
        }

        private static IEnumerable<Vector3> Corners(Bounds b) {
            return
                from x in new[] { b.min.x, b.max.x }
                from y in new[] { b.min.y, b.max.y }
                from z in new[] { b.min.z, b.max.z }
                select new Vector3(x, y, z);
        }

        // Radar reflects off the nearest surface, strongest where that surface faces the radar.
        // Unity's depth-normals shader writes exactly that surface's view-space normal.
        private static Material FacingMaterial() {
            if (facingMaterial == null) {
                var shader = Shader.Find("Hidden/Internal-DepthNormalsTexture");
                if (shader == null) {
                    throw new InvalidOperationException("Depth-normals shader not available");
                }
                facingMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            return facingMaterial;
        }

        // A surface facing the radar can never encode to near zero, so that marks the cleared background
        private static float? DecodeFacing(Color encoded) {
            if (encoded.r + encoded.g < 0.1f) {
                return null;
            }
            return Mathf.Clamp01(DecodeViewNormalZ(encoded));
        }

        // Inverse of Unity's EncodeViewNormalStereo
        private static float DecodeViewNormalZ(Color encoded) {
            const float scale = 1.7777f;
            var x = encoded.r * 2 * scale - scale;
            var y = encoded.g * 2 * scale - scale;
            return 2 / (x * x + y * y + 1) - 1;
        }

        private static Texture2D Stylize(float[,] returns, RadarPreviewSettings settings) {
            var size = returns.GetLength(0);
            var random = new System.Random();
            var received = Generate(size, (x, y) => returns[x, y] + ExponentialNoise(random, settings.NoiseMean));
            var glowing = WithBloom(received, settings);
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++) {
                var scanline = y % 2 == 0 ? 1 : settings.ScanlineBrightness;
                for (var x = 0; x < size; x++) {
                    pixels[y * size + x] = Phosphor(Mathf.Clamp01(glowing[x, y] * scanline));
                }
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            texture.SetPixels(pixels);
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
        private static float[,] WithBloom(float[,] signal, RadarPreviewSettings settings) {
            var kernel = GaussianKernel(settings.ClampedBloomSigmaPixels);
            var scattered = Blurred(Blurred(signal, kernel, 1, 0), kernel, 0, 1);
            var share = settings.ClampedBloomStrength;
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
