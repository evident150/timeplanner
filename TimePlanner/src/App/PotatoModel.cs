using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using TimePlanner.Core;

namespace TimePlanner.App
{
    static class PotatoModel
    {
        sealed class Part
        {
            public string Name;
            public string Material;
            public MeshGeometry3D Mesh;
            public double X, Y, Z;
            public TranslateTransform3D Offset;
        }

        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public static Model3DGroup Load(out Action<bool> animate)
        {
            Dictionary<string, Color> materials = LoadMaterials();
            List<Point3D> vertices = new List<Point3D>();
            List<Vector3D> normals = new List<Vector3D>();
            List<Part> parts = new List<Part>();
            Part current = null;
            string objectName = "";

            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("TimePlanner.PotatoMine.obj"))
            using (StreamReader reader = new StreamReader(stream))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    string trimmed = line.Trim();
                    if (trimmed.Length == 0 || trimmed[0] == '#') continue;
                    string[] fields = trimmed.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (fields[0] == "v" && fields.Length >= 4)
                        vertices.Add(new Point3D(Number(fields[1]), Number(fields[2]), Number(fields[3])));
                    else if (fields[0] == "vn" && fields.Length >= 4)
                        normals.Add(new Vector3D(Number(fields[1]), Number(fields[2]), Number(fields[3])));
                    else if (fields[0] == "o")
                    {
                        objectName = trimmed.Substring(2).Trim();
                        current = null;
                    }
                    else if (fields[0] == "usemtl" && fields.Length >= 2)
                    {
                        string name = trimmed.Substring(trimmed.IndexOf(' ') + 1).Trim();
                        if (objectName == "地面") current = null;
                        else
                        {
                            current = new Part { Name = objectName, Material = name, Mesh = new MeshGeometry3D() };
                            parts.Add(current);
                        }
                    }
                    else if (fields[0] == "f" && fields.Length >= 4 && current != null)
                    {
                        int[] vi = new int[fields.Length - 1];
                        int[] ni = new int[fields.Length - 1];
                        for (int i = 1; i < fields.Length; i++)
                        {
                            string[] indices = fields[i].Split('/');
                            vi[i - 1] = ResolveIndex(indices[0], vertices.Count);
                            ni[i - 1] = indices.Length > 2 && indices[2].Length > 0
                                ? ResolveIndex(indices[2], normals.Count) : -1;
                        }
                        for (int i = 1; i < vi.Length - 1; i++)
                        {
                            AddVertex(current.Mesh, vertices[vi[0]], NormalAt(normals, ni[0]));
                            AddVertex(current.Mesh, vertices[vi[i]], NormalAt(normals, ni[i]));
                            AddVertex(current.Mesh, vertices[vi[i + 1]], NormalAt(normals, ni[i + 1]));
                        }
                    }
                }
            }

            if (parts.Count == 0) throw new InvalidDataException("土豆地雷模型没有可显示的网格。");
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            for (int p = 0; p < parts.Count; p++)
                for (int i = 0; i < parts[p].Mesh.Positions.Count; i++)
                {
                    Point3D point = parts[p].Mesh.Positions[i];
                    minX = Math.Min(minX, point.X); maxX = Math.Max(maxX, point.X);
                    minY = Math.Min(minY, point.Y); maxY = Math.Max(maxY, point.Y);
                    minZ = Math.Min(minZ, point.Z); maxZ = Math.Max(maxZ, point.Z);
                }
            double centerX = (minX + maxX) / 2, centerY = (minY + maxY) / 2, centerZ = (minZ + maxZ) / 2;
            double span = Math.Max(maxX - minX, Math.Max(maxY - minY, maxZ - minZ));
            double scale = 3.1 / Math.Max(0.01, span);
            Model3DGroup group = new Model3DGroup();
            for (int p = 0; p < parts.Count; p++)
            {
                Part part = parts[p];
                for (int i = 0; i < part.Mesh.Positions.Count; i++)
                {
                    Point3D point = part.Mesh.Positions[i];
                    part.Mesh.Positions[i] = new Point3D((point.X - centerX) * scale,
                        (point.Y - centerY) * scale, (point.Z - centerZ) * scale);
                }
                part.X = (part.Mesh.Bounds.X + part.Mesh.Bounds.SizeX / 2) * 1.65;
                part.Y = (part.Mesh.Bounds.Y + part.Mesh.Bounds.SizeY / 2) * 1.65;
                part.Z = (part.Mesh.Bounds.Z + part.Mesh.Bounds.SizeZ / 2) * 1.65;
                Color color;
                if (!materials.TryGetValue(part.Material, out color)) color = Theme.C("#9A6842");
                DiffuseMaterial material = new DiffuseMaterial(new SolidColorBrush(color));
                GeometryModel3D model = new GeometryModel3D(part.Mesh, material) { BackMaterial = material };
                part.Offset = new TranslateTransform3D();
                model.Transform = part.Offset;
                group.Children.Add(model);
            }

            animate = delegate(bool explode)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    Part part = parts[i];
                    Animate(part.Offset, "OffsetX", explode ? part.X : 0);
                    Animate(part.Offset, "OffsetY", explode ? part.Y : 0);
                    Animate(part.Offset, "OffsetZ", explode ? part.Z : 0);
                }
            };
            return group;
        }

        static void AddVertex(MeshGeometry3D mesh, Point3D point, Vector3D normal)
        {
            mesh.TriangleIndices.Add(mesh.Positions.Count);
            mesh.Positions.Add(point);
            mesh.Normals.Add(normal);
        }

        static Vector3D NormalAt(List<Vector3D> normals, int index)
        {
            if (index < 0 || index >= normals.Count) return new Vector3D(0, 1, 0);
            return normals[index];
        }

        static int ResolveIndex(string value, int count)
        {
            int index = int.Parse(value, Invariant);
            return index > 0 ? index - 1 : count + index;
        }

        static double Number(string value) { return double.Parse(value, Invariant); }

        static Dictionary<string, Color> LoadMaterials()
        {
            Dictionary<string, Color> result = new Dictionary<string, Color>();
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("TimePlanner.PotatoMine.mtl"))
            using (StreamReader reader = new StreamReader(stream))
            {
                string name = null, line;
                while ((line = reader.ReadLine()) != null)
                {
                    string trimmed = line.Trim();
                    if (trimmed.StartsWith("newmtl ", StringComparison.Ordinal))
                        name = trimmed.Substring(7).Trim();
                    else if (name != null && trimmed.StartsWith("Kd ", StringComparison.Ordinal))
                    {
                        string[] rgb = trimmed.Substring(3).Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (rgb.Length >= 3)
                            result[name] = Color.FromRgb(ToByte(Number(rgb[0])), ToByte(Number(rgb[1])), ToByte(Number(rgb[2])));
                    }
                }
            }
            result["皮-土豆"] = Theme.C("#AD804A");
            result["土块-浅"] = Theme.C("#9A6A3B");
            result["土块-深"] = Theme.C("#634026");
            return result;
        }

        static byte ToByte(double value) { return (byte)Math.Max(0, Math.Min(255, Math.Round(value * 255))); }

        static void Animate(TranslateTransform3D transform, string property, double value)
        {
            System.Windows.Media.Animation.DoubleAnimation animation =
                new System.Windows.Media.Animation.DoubleAnimation(value, TimeSpan.FromMilliseconds(420))
                {
                    EasingFunction = new System.Windows.Media.Animation.CubicEase
                    {
                        EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
                    }
                };
            transform.BeginAnimation(property == "OffsetX" ? TranslateTransform3D.OffsetXProperty :
                property == "OffsetY" ? TranslateTransform3D.OffsetYProperty : TranslateTransform3D.OffsetZProperty, animation);
        }
    }
}
