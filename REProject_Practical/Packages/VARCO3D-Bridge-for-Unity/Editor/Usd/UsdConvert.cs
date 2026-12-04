// ============================================================================
// USD → Unity coordinate conversion.
//
// USD is right-handed; Unity is left-handed with +Y up. As in Unity's USD
// Importer, handedness is changed by negating Z.
// Z-up stages are first rotated to Y-up, and metersPerUnit scales lengths
// to meters.
//
//   B = basis change (orthonormal, det = -1):
//         Y-up: (x, y, z) → (x, y, -z)
//         Z-up: (x, y, z) → (x, z,  y)
//   S = B · metersPerUnit
//
//   point      p' = S p
//   direction  d' = B d                (normals: B is orthonormal)
//   transform  M' = S M S⁻¹            (joint / xform matrices)
//   TRS        built in USD space, conjugated, then decomposed
//
// Winding: the reflection turns counter-clockwise (USD front faces) into
// clockwise, which is Unity's front face — but the reflection also flips
// the view, so triangles must be reversed (see UsdMeshBuilder).
//
// Matrix layout: USD writes row-vector matrices row by row (translation in
// the last row). Unity Matrix4x4 is column-vector, so M_unity = transpose.
// Quaternions are written (real, i, j, k).
// ============================================================================

using UnityEngine;

namespace NCAI.VARCO3D.Bridge.Usd
{
    internal sealed class UsdConvert
    {
        public readonly bool ZUp;
        public readonly float MetersPerUnit;

        private readonly Matrix4x4 _s;
        private readonly Matrix4x4 _sInv;

        public UsdConvert(UsdLayer layer)
        {
            ZUp = layer.GetString("upAxis", "Y") == "Z";
            // USD's fallback when metersPerUnit is not authored is 0.01 (centimeters).
            double mpu = layer.GetDouble("metersPerUnit", 0.01);
            MetersPerUnit = mpu > 0 ? (float)mpu : 0.01f;

            Matrix4x4 b = Matrix4x4.identity;
            if (ZUp)
            {
                // columns: x → x, y → z, z → y
                b.SetColumn(0, new Vector4(1, 0, 0, 0));
                b.SetColumn(1, new Vector4(0, 0, 1, 0));
                b.SetColumn(2, new Vector4(0, 1, 0, 0));
            }
            else
            {
                b.m22 = -1;
            }

            _s = b * Matrix4x4.Scale(Vector3.one * MetersPerUnit);
            _sInv = Matrix4x4.Scale(Vector3.one / MetersPerUnit) * b.transpose;
        }

        public Vector3 Point(float x, float y, float z)
            => ZUp
                ? new Vector3(x, z, y) * MetersPerUnit
                : new Vector3(x, y, -z) * MetersPerUnit;

        public Vector3 Direction(float x, float y, float z)
            => ZUp ? new Vector3(x, z, y) : new Vector3(x, y, -z);

        /// <summary>USD matrix4d (16 doubles from <paramref name="offset"/>) → Unity matrix.</summary>
        public Matrix4x4 Matrix(double[] usd, int offset)
        {
            var m = new Matrix4x4();
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                    m[r, c] = (float)usd[offset + c * 4 + r];
            return Conjugate(m);
        }

        /// <summary>Re-express a USD-space (column-vector) transform in Unity space.</summary>
        public Matrix4x4 Conjugate(Matrix4x4 usdSpace) => _s * usdSpace * _sInv;

        /// <summary>Inverse of <see cref="Conjugate"/>: a Unity-space transform back in USD space.</summary>
        public Matrix4x4 Unconjugate(Matrix4x4 unitySpace) => _sInv * unitySpace * _s;

        /// <summary>
        /// Local TRS (USD space, quaternion as w, x, y, z) → Unity local TRS.
        /// </summary>
        public void Trs(Vector3 t, float qw, float qx, float qy, float qz, Vector3 s,
            out Vector3 position, out Quaternion rotation, out Vector3 scale)
        {
            var q = new Quaternion(qx, qy, qz, qw);
            float len = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            q = len > 1e-12f ? new Quaternion(q.x / len, q.y / len, q.z / len, q.w / len) : Quaternion.identity;
            Decompose(Conjugate(Matrix4x4.TRS(t, q, s)), out position, out rotation, out scale);
        }

        /// <summary>Split a Unity-space transform into localPosition / localRotation / localScale.</summary>
        public static void Decompose(Matrix4x4 m, out Vector3 position, out Quaternion rotation, out Vector3 scale)
        {
            position = m.GetColumn(3);
            Vector3 c0 = m.GetColumn(0), c1 = m.GetColumn(1), c2 = m.GetColumn(2);
            scale = new Vector3(c0.magnitude, c1.magnitude, c2.magnitude);
            // A mirrored matrix (negative determinant) keeps one negative scale axis.
            if (Vector3.Dot(Vector3.Cross(c0, c1), c2) < 0) scale.x = -scale.x;

            if (Mathf.Abs(scale.x) < 1e-12f || scale.y < 1e-12f || scale.z < 1e-12f)
            {
                rotation = Quaternion.identity;
                return;
            }
            rotation = Quaternion.LookRotation(c2 / scale.z, c1 / scale.y);
        }
    }
}
