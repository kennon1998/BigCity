using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Renders a stride as a contact sheet and reports its body mechanics, so walk problems can be seen and measured.</summary>
public static class GaitCheck
{
    public static string Run(string outPath, string modelPath, string[] clipNames, bool front = false)
    {
        const int cols = 8, w = 240, h = 400;
        var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath));
        var pos = new Vector3(6f, .01f, -22f);
        model.transform.SetPositionAndRotation(pos, Quaternion.identity);
        var anim = model.GetComponent<Animator>();
        var camGo = new GameObject("GaitCam");
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 26f;
        cam.backgroundColor = new Color(.45f, .47f, .5f);
        cam.clearFlags = CameraClearFlags.SolidColor;
        camGo.transform.position = pos + (front ? new Vector3(0f, .95f, 4.6f) : new Vector3(4.6f, .95f, 0f));
        camGo.transform.LookAt(pos + Vector3.up * .95f);
        var lightGo = new GameObject("GaitLight");
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Directional;
        lightGo.transform.rotation = Quaternion.Euler(50f, -60f, 0f);

        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var sheet = new Texture2D(cols * w, clipNames.Length * h, TextureFormat.RGB24, false);
        var read = new Texture2D(w, h, TextureFormat.RGB24, false);
        cam.targetTexture = rt;
                Vector3 P(HumanBodyBones b) => anim.GetBoneTransform(b).position;
        var log = "";
        for (int row = 0; row < clipNames.Length; row++)
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath($"Assets/GasStation/Animation/Mocap/{clipNames[row]}.fbx").OfType<AnimationClip>().First(c => !c.name.StartsWith("__"));
            float minKnee = 999f, hipLow = 99f, hipHigh = -99f, lean = 0f, footLift = 0f, minSep = 99f, swing = 0f, armSwing = 0f, footLow = 99f;
            float zMin = 99f, zMax = -99f, hzMin = 99f, hzMax = -99f;
            const int n = 48;
            for (int k = 0; k < n; k++)
            {
                clip.SampleAnimation(model, clip.length * k / n);
                var hipL = P(HumanBodyBones.LeftUpperLeg); var knee = P(HumanBodyBones.LeftLowerLeg); var foot = P(HumanBodyBones.LeftFoot); var footR = P(HumanBodyBones.RightFoot);
                var hips = P(HumanBodyBones.Hips); var head = P(HumanBodyBones.Head); var hand = P(HumanBodyBones.LeftHand);
                minKnee = Mathf.Min(minKnee, Vector3.Angle(hipL - knee, foot - knee));
                hipLow = Mathf.Min(hipLow, hips.y); hipHigh = Mathf.Max(hipHigh, hips.y);
                lean += Mathf.Atan2(head.z - hips.z, head.y - hips.y) * Mathf.Rad2Deg / n;
                footLift = Mathf.Max(footLift, foot.y); footLow = Mathf.Min(footLow, foot.y);
                minSep = Mathf.Min(minSep, Mathf.Abs(foot.x - footR.x));
                zMin = Mathf.Min(zMin, foot.z - hips.z); zMax = Mathf.Max(zMax, foot.z - hips.z);
                hzMin = Mathf.Min(hzMin, hand.z - hips.z); hzMax = Mathf.Max(hzMax, hand.z - hips.z);
            }
            swing = zMax - zMin;
            armSwing = hzMax - hzMin;
            log += $"{clipNames[row]}: {clip.length:F2}s, deepest knee {minKnee:F0} deg, hip bob {(hipHigh - hipLow) * 100f:F1} cm, hip height {hipHigh:F2}, lean {lean:F1} deg, foot swing {swing:F2} m, foot lift {(footLift - footLow) * 100f:F0} cm, min foot gap {minSep * 100f:F0} cm, arm swing {armSwing:F2} m\n";
            for (int c = 0; c < cols; c++)
            {
                clip.SampleAnimation(model, clip.length * c / cols);
                var hip = P(HumanBodyBones.Hips);
                camGo.transform.position = new Vector3(hip.x, .95f, hip.z) + (front ? new Vector3(0f, 0f, 4.6f) : new Vector3(4.6f, 0f, 0f));
                camGo.transform.LookAt(new Vector3(hip.x, .95f, hip.z));
                cam.Render();
                RenderTexture.active = rt;
                read.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                read.Apply();
                sheet.SetPixels(c * w, (clipNames.Length - 1 - row) * h, w, h, read.GetPixels());
            }
        }
        sheet.Apply();
        File.WriteAllBytes(outPath, sheet.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = null;
        Object.DestroyImmediate(camGo);
        Object.DestroyImmediate(lightGo);
        Object.DestroyImmediate(model);
        rt.Release();
        return log;
    }
}
