using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kessleract {
    public class Preview : IDisposable {
        private class MeshDraw {
            public Mesh Mesh;
            public Matrix4x4 Matrix;
            public bool IsBaked;
            // The texture and tint of each submesh
            public MaterialPropertyBlock[] Surfaces;
        }

        // Writes the view-space normal of the nearest surface
        private static readonly Lazy<Material> normalMaterial = new Lazy<Material>(() => MaterialWith("Hidden/Internal-DepthNormalsTexture"));
        private static readonly Lazy<Material> textureMaterial = new Lazy<Material>(() => MaterialWith("KSP/Unlit"));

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

        public Preview(Vessel vessel) {
            this.vessel = vessel;
            allDraws = VesselMeshDraws(vessel);
        }

        public void Dispose() {
            foreach (var draw in allDraws.Where(d => d.IsBaked)) {
                UnityEngine.Object.Destroy(draw.Mesh);
            }
        }

        public static Image Nothing(double distanceMeters, PreviewSettings settings) {
            var size = settings.ResolutionAt(distanceMeters);
            return new Image { Texture = PreviewEffects.Apply(size, (x, y) => Color.black, settings) };
        }

        // The sunlight is the direction towards the sun, or null if the vessel is in shadow
        public Image Render(Vector3 lineOfSight, Vector3 up, Vector3? sunlight, PreviewSettings settings) {
            // Meshes generated for a loaded vessel, such as fairings, disappear when it is unloaded
            var draws = allDraws.Where(d => d.Mesh != null).ToList();
            if (draws.Count == 0) {
                return Nothing(lineOfSight.magnitude, settings);
            }
            var toVessel = Quaternion.Inverse(vessel.transform.rotation);
            var frame = FrameOf(draws, toVessel * lineOfSight.normalized, toVessel * up);
            var halfExtent = HalfExtent(frame, settings.MarginFraction);
            var size = settings.ResolutionAt(lineOfSight.magnitude, 2 * halfExtent);
            var isRadar = settings.Style == PreviewStyle.Radar;
            var normals = RenderPixels(draws, frame, halfExtent, size, normalMaterial.Value).Select(DecodeNormal).ToArray();
            var surfaceColors = isRadar
                ? Enumerable.Repeat(Color.white, size * size).ToArray()
                : RenderPixels(draws, frame, halfExtent, size, textureMaterial.Value);
            var viewSunlight = sunlight is Vector3 direction ? ViewDirection(frame, toVessel * direction) : Vector3.zero;
            var light = normals.Select((normal, i) => normal is Vector3 n
                ? surfaceColors[i] * Mathf.Lerp(settings.MinimumBrightness, settings.MaximumBrightness, isRadar ? RadarReflection(n) : SunReflection(n, viewSunlight))
                : Color.black
            ).ToArray();
            var pixelSize = 2 * halfExtent / size;
            var litPixels = normals.Count(normal => normal.HasValue);
            return new Image {
                Texture = PreviewEffects.Apply(size, (x, y) => light[y * size + x], settings),
                CrossSectionSquareMeters = litPixels * pixelSize * pixelSize
            };
        }

        // Radar is strongest where the surface faces the radar
        private static float RadarReflection(Vector3 viewNormal) {
            return Mathf.Pow(Mathf.Clamp01(viewNormal.z), 2);
        }

        private static float SunReflection(Vector3 viewNormal, Vector3 viewSunlight) {
            return Mathf.Clamp01(Vector3.Dot(viewNormal, viewSunlight));
        }

        // In view space, the z axis points towards the viewer
        private static Vector3 ViewDirection(Frame frame, Vector3 vesselDirection) {
            return Vector3.Scale(frame.Look.MultiplyVector(vesselDirection), new Vector3(1, 1, -1));
        }

        private static List<MeshDraw> VesselMeshDraws(Vessel vessel) {
            var stopwatch = Stopwatch.StartNew();
            var draws = vessel.loaded
                ? vessel.parts.SelectMany(part => MeshDraws(part, vessel.transform.worldToLocalMatrix)).ToList()
                : vessel.protoVessel.protoPartSnapshots.SelectMany(snapshot => PosedPart.With(snapshot, part => MeshDraws(part, Matrix4x4.identity))).ToList();
            Log.Info($"Collected {draws.Count} meshes of {vessel.vesselName} for the preview in {stopwatch.ElapsedMilliseconds} ms");
            return draws;
        }

        private static List<MeshDraw> MeshDraws(Part part, Matrix4x4 worldToVessel) {
            // Parts are nested in their parent part, so only the part's own model is searched
            var model = part.transform.Find("model") ?? part.transform;
            var staticMeshes = model.GetComponentsInChildren<MeshFilter>()
                .Where(filter => filter.sharedMesh != null && IsRendered(filter.GetComponent<Renderer>()))
                .Select(filter => new MeshDraw {
                    Mesh = filter.sharedMesh,
                    Matrix = worldToVessel * filter.transform.localToWorldMatrix,
                    Surfaces = Surfaces(filter.GetComponent<Renderer>(), filter.sharedMesh)
                });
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
            return new MeshDraw { Mesh = mesh, Matrix = worldToVessel * unscaled, IsBaked = true, Surfaces = Surfaces(renderer, mesh) };
        }

        private static MaterialPropertyBlock[] Surfaces(Renderer renderer, Mesh mesh) {
            var materials = renderer.sharedMaterials;
            return Enumerable.Range(0, mesh.subMeshCount).Select(submesh => Surface(materials.ElementAtOrDefault(submesh))).ToArray();
        }

        // Only keeps the texture and tint, as the material can disappear together with the part
        private static MaterialPropertyBlock Surface(Material material) {
            var surface = new MaterialPropertyBlock();
            if (material != null && material.HasProperty("_MainTex") && material.mainTexture != null) {
                var scale = material.mainTextureScale;
                var offset = material.mainTextureOffset;
                surface.SetTexture("_MainTex", material.mainTexture);
                surface.SetVector("_MainTex_ST", new Vector4(scale.x, scale.y, offset.x, offset.y));
            }
            if (material != null && material.HasProperty("_Color")) {
                surface.SetColor("_Color", material.color);
            }
            return surface;
        }

        private static Frame FrameOf(List<MeshDraw> draws, Vector3 viewDirection, Vector3 up) {
            var look = Matrix4x4.Rotate(Quaternion.Inverse(Quaternion.LookRotation(viewDirection, up)));
            var corners = draws.SelectMany(d => Corners(d.Mesh.bounds).Select(c => look.MultiplyPoint3x4(d.Matrix.MultiplyPoint3x4(c)))).ToList();
            return new Frame { Look = look, Min = corners.Aggregate(Vector3.Min), Max = corners.Aggregate(Vector3.Max) };
        }

        private static float HalfExtent(Frame frame, float marginFraction) {
            return Mathf.Max(frame.Span, 0.1f) / 2 / (1 - 2 * marginFraction);
        }

        private static Color[] RenderPixels(List<MeshDraw> draws, Frame frame, float halfExtent, int size, Material material) {
            var centre = (frame.Min + frame.Max) / 2;
            var halfDepth = (frame.Max.z - frame.Min.z) / 2 + 1;

            var view = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.Translate(-centre) * frame.Look;
            var projection = Matrix4x4.Ortho(-halfExtent, halfExtent, -halfExtent, halfExtent, -halfDepth, halfDepth);

            var target = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32);
            var commands = new CommandBuffer { name = "Kessleract preview" };
            commands.SetRenderTarget(target);
            commands.ClearRenderTarget(true, true, Color.clear);
            commands.SetViewProjectionMatrices(view, projection);
            // The other passes of the shaders are for deferred lighting
            const int forwardPass = 0;
            foreach (var draw in draws) {
                for (var submesh = 0; submesh < draw.Mesh.subMeshCount; submesh++) {
                    commands.DrawMesh(draw.Mesh, draw.Matrix, material, submesh, forwardPass, draw.Surfaces[submesh]);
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
            return pixels;
        }

        private static IEnumerable<Vector3> Corners(Bounds b) {
            return
                from x in new[] { b.min.x, b.max.x }
                from y in new[] { b.min.y, b.max.y }
                from z in new[] { b.min.z, b.max.z }
                select new Vector3(x, y, z);
        }

        private static Material MaterialWith(string shaderName) {
            var shader = Shader.Find(shaderName);
            if (shader == null) {
                throw new InvalidOperationException($"Shader {shaderName} not available");
            }
            return new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        // A surface facing the viewer can never encode to near zero, so that marks the cleared background
        private static Vector3? DecodeNormal(Color encoded) {
            return encoded.r + encoded.g < 0.1f ? (Vector3?)null : DecodeViewNormal(encoded);
        }

        // Inverse of Unity's EncodeViewNormalStereo
        private static Vector3 DecodeViewNormal(Color encoded) {
            const float scale = 1.7777f;
            var x = encoded.r * 2 * scale - scale;
            var y = encoded.g * 2 * scale - scale;
            var g = 2 / (x * x + y * y + 1);
            return new Vector3(g * x, g * y, g - 1);
        }
    }
}
