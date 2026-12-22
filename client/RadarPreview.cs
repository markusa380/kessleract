using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kessleract {
    public static class RadarPreview {
        private class PlacedPart {
            public AvailablePart Info;
            public Vector3 Position;
            public Quaternion Rotation;
            public string VariantName;
        }

        private class MeshDraw {
            public Mesh Mesh;
            public Matrix4x4 Matrix;
        }

        private static Material facingMaterial;

        public class Image {
            public Texture2D Texture;
            public float CrossSectionSquareMeters;
        }

        private class Frame {
            public Matrix4x4 Look;
            public Vector3 Min;
            public Vector3 Max;

            public float Span => Mathf.Max(Max.x - Min.x, Max.y - Min.y);
        }

        public static Image Render(Vessel vessel, Vector3 viewDirection, Vector3 up, RadarPreviewSettings settings) {
            var size = settings.ClampedResolution;
            var toVessel = Quaternion.Inverse(vessel.transform.rotation);
            var draws = PlacedParts(vessel).SelectMany(MeshDraws).ToList();
            if (draws.Count == 0) {
                return new Image { Texture = Stylize(new float[size, size], settings), CrossSectionSquareMeters = 0 };
            }
            var frame = FrameOf(draws, toVessel * viewDirection, toVessel * up);
            var halfExtent = HalfExtent(frame, settings.ClampedMarginFraction);
            var facing = RenderFacing(draws, frame, halfExtent, size);
            var pixelSize = 2 * halfExtent / size;
            var litPixels = facing.Cast<float?>().Count(f => f.HasValue);
            var returns = Generate(size, (x, y) => facing[x, y] is float f ? settings.MinimumReturn + (settings.MaximumReturn - settings.MinimumReturn) * f * f : 0);
            return new Image { Texture = Stylize(returns, settings), CrossSectionSquareMeters = litPixels * pixelSize * pixelSize };
        }

        private static IEnumerable<PlacedPart> PlacedParts(Vessel vessel) {
            return vessel.loaded
                ? vessel.parts.Select(PlacedPartOf)
                : vessel.protoVessel.protoPartSnapshots.Select(PlacedPartOf);
        }

        private static PlacedPart PlacedPartOf(Part part) {
            return new PlacedPart {
                Info = part.partInfo,
                Position = part.orgPos,
                Rotation = part.orgRot,
                VariantName = part.variants?.SelectedVariant?.Name
            };
        }

        private static PlacedPart PlacedPartOf(ProtoPartSnapshot snapshot) {
            return new PlacedPart {
                Info = snapshot.partInfo,
                Position = snapshot.position,
                Rotation = snapshot.rotation,
                VariantName = snapshot.FindModule("ModulePartVariants")?.moduleValues?.GetValue("selectedVariant")
            };
        }

        private static IEnumerable<MeshDraw> MeshDraws(PlacedPart part) {
            var prefab = part.Info?.partPrefab;
            if (prefab == null) {
                return Enumerable.Empty<MeshDraw>();
            }
            var partToVessel = Matrix4x4.TRS(part.Position, part.Rotation, Vector3.one);
            var prefabToPart = prefab.transform.worldToLocalMatrix;
            var variantSwitches = VariantSwitches(part, prefab);
            var staticMeshes = prefab.GetComponentsInChildren<MeshFilter>(true)
                .Where(filter => IsRendered(filter.GetComponent<Renderer>(), prefab.transform, variantSwitches))
                .Select(filter => new { filter.sharedMesh, filter.transform });
            var skinnedMeshes = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(renderer => IsRendered(renderer, prefab.transform, variantSwitches))
                .Select(renderer => new { renderer.sharedMesh, renderer.transform });
            return staticMeshes.Concat(skinnedMeshes)
                .Where(m => m.sharedMesh != null)
                .Select(m => new MeshDraw { Mesh = m.sharedMesh, Matrix = partToVessel * prefabToPart * m.transform.localToWorldMatrix })
                .ToList();
        }

        // Prefabs never start, so KSP never applies their variant; apply the part's stored variant, or its default, here
        private static Dictionary<Transform, bool> VariantSwitches(PlacedPart part, Part prefab) {
            var variant = (part.VariantName == null ? null : part.Info.GetVariant(part.VariantName)) ?? prefab.variants?.SelectedVariant;
            var switches = new Dictionary<Transform, bool>();
            if (variant == null) {
                return switches;
            }
            var model = prefab.transform.Find("model") ?? prefab.transform;
            var modelTransforms = model.GetComponentsInChildren<Transform>(true);
            foreach (var info in variant.InfoGameObjects) {
                var target = modelTransforms.FirstOrDefault(t => t.name == info.Name);
                if (target != null) {
                    switches[target] = info.Status;
                }
            }
            return switches;
        }

        // The prefab itself is inactive, so activeInHierarchy is always false; only the parts below it decide visibility
        private static bool IsRendered(Renderer renderer, Transform prefabRoot, Dictionary<Transform, bool> variantSwitches) {
            if (renderer == null || !renderer.enabled) {
                return false;
            }
            for (var t = renderer.transform; t != prefabRoot; t = t.parent) {
                if (!(variantSwitches.TryGetValue(t, out var switchedOn) ? switchedOn : t.gameObject.activeSelf)) {
                    return false;
                }
            }
            return true;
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
            return Generate(image.GetLength(0), (x, y) => Enumerable.Range(-radius, kernel.Length)
                .Sum(k => kernel[k + radius] * PixelOrBlack(image, x + k * dx, y + k * dy)));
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
