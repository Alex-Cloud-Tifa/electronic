using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using System.Runtime.Serialization;

class AssemblyChecks
{
    static int count;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL " + label);
        count++;
        Console.WriteLine("PASS " + label);
    }
    static IEnumerable<MethodBase> Calls(MethodInfo method)
    {
        var codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.FieldType == typeof(OpCode)).Select(f => (OpCode)f.GetValue(null))
            .ToDictionary(c => unchecked((ushort)c.Value));
        byte[] il = method.GetMethodBody().GetILAsByteArray();
        for (int pos = 0; pos < il.Length;)
        {
            ushort value = il[pos++];
            if (value == 0xfe) value = (ushort)(0xfe00 | il[pos++]);
            OpCode op = codes[value];
            if (op.OperandType == OperandType.InlineMethod)
                yield return method.Module.ResolveMethod(BitConverter.ToInt32(il, pos));
            switch (op.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar: pos++; break;
                case OperandType.InlineVar: pos += 2; break;
                case OperandType.InlineI8:
                case OperandType.InlineR: pos += 8; break;
                case OperandType.InlineSwitch: pos += 4 + 4 * BitConverter.ToInt32(il, pos); break;
                default: pos += 4; break;
            }
        }
    }
    static void Main(string[] args)
    {
        string output = Path.GetFullPath(args[0]);
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) => {
            string file = Path.Combine(output, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(file) ? Assembly.LoadFrom(file) : null;
        };
        var common = Assembly.LoadFrom(Path.Combine(output, "CommonCls.dll"));
        var vision = Assembly.LoadFrom(Path.Combine(output, "xbVP_Control.dll"));
        var app = Assembly.LoadFrom(Path.Combine(output, "电极帽缺陷检测.exe"));
        Type acq = common.GetType("CommonCls.ImgAcqFIFO", true);
        Type runner = vision.GetType("VisionControl.VisionControl", true);
        Type form = app.GetType("VisionApplication.FrmMainUI", true);
        Type[] oldAcq = {typeof(bool),typeof(bool),typeof(int),typeof(int)};
        Type[] freshAcq = {typeof(bool),typeof(bool),typeof(int),typeof(int),typeof(bool)};
        Check(acq.GetMethod("GrabOneFrameCogFormat", oldAcq) != null, "real assembly preserves old acquisition signature");
        Check(acq.GetMethod("GrabOneFrameCogFormat", freshAcq) != null, "real assembly has fresh-frame overload");
        Check(runner.GetMethod("RunOneTime", new[]{typeof(int)}) != null, "real assembly preserves old vision signature");
        MethodInfo run = runner.GetMethod("RunOneTime", new[]{typeof(int),typeof(bool)});
        Check(run != null, "real assembly has vision fresh-frame overload");
        Check(Calls(run).Any(m => m.Name == "GrabOneFrameCogFormat" && m.GetParameters().Length == 5), "real vision IL passes fresh-frame request to acquisition");
        Check(Calls(run).Any(m => m.Name == "DLInfer") && Calls(run).Any(m => m.Name == "SetVPPImage"), "real vision IL retains deep and VPP branches");
        MethodInfo manual = form.GetMethod("RunOneTimeThread", BindingFlags.Instance | BindingFlags.NonPublic, null, new[]{typeof(bool)}, null);
        var calls = Calls(manual).ToArray();
        Check(calls.Any(m => m.Name == "RunOneTime" && m.GetParameters().Length == 2), "real manual IL uses fresh-frame vision overload");
        Check(calls.Any(m => m.Name == "PrepareSingleRunLights") && calls.Any(m => m.Name == "BeginSingleRunLight"), "real manual IL opens resolved light controllers");
        Check(calls.Any(m => m.Name == "CloseSingleRunLights") && manual.GetMethodBody().ExceptionHandlingClauses.Count(c => c.Flags == ExceptionHandlingClauseOptions.Finally) >= 2, "real manual IL has job and batch finally cleanup");
        MethodInfo oldRun = runner.GetMethod("RunOneTime", new[]{typeof(int)});
        Check(Calls(oldRun).Any(m=>m == run), "real old signature delegates to new implementation");
        // Execute only validation branches; no camera creation, native SDK call or device access.
        object blank = FormatterServices.GetUninitializedObject(acq);
        var fresh = acq.GetMethod("GrabOneFrameCogFormat", freshAcq);
        Check(!(bool)fresh.Invoke(blank, new object[]{false,true,0,-1,true}), "real fresh acquisition rejects invalid camera before SDK access");
        Check(!(bool)fresh.Invoke(blank, new object[]{false,false,0,0,true}), "real fresh acquisition rejects disabled job before SDK access");
        MethodInfo brightness = acq.GetMethod("IsNearBlackLightedFrame", BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo parametersField = acq.GetField("cup", BindingFlags.Instance | BindingFlags.NonPublic);
        object parameters = FormatterServices.GetUninitializedObject(parametersField.FieldType);
        FieldInfo camerasField = parametersField.FieldType.GetField("p_Cam");
        Type cameraType = camerasField.FieldType.GetElementType();
        Array cameras = Array.CreateInstance(cameraType, 2);
        object camera = Activator.CreateInstance(cameraType);
        cameraType.GetField("iMonoType").SetValue(camera, 1);
        cameras.SetValue(camera, 0);
        camerasField.SetValue(parameters, cameras);
        parametersField.SetValue(blank, parameters);
        FieldInfo bytesField = acq.GetField("bImgSrcData");
        bytesField.SetValue(blank, new byte[][] { new byte[12000], new byte[12000] });
        Check((bool)brightness.Invoke(blank, new object[]{0,0d,0d}), "real brightness guard rejects black color data");
        bytesField.SetValue(blank, new byte[][] { Enumerable.Repeat((byte)90,12000).ToArray(), null });
        Check(!(bool)brightness.Invoke(blank, new object[]{0,0d,0d}), "real brightness guard accepts illuminated color data");
        byte[] red = new byte[12000];
        for (int i=2;i<red.Length;i+=3) red[i]=64;
        bytesField.SetValue(blank, new byte[][] { red, null });
        Check(!(bool)brightness.Invoke(blank, new object[]{0,0d,0d}), "real brightness guard accepts red illumination");
        cameraType.GetField("iMonoType").SetValue(camera, 0);
        cameras.SetValue(camera, 0);
        bytesField.SetValue(blank, new byte[][] { new byte[4096], null });
        Check((bool)brightness.Invoke(blank, new object[]{0,0d,0d}), "real brightness guard rejects black mono data");
        Check(Calls(fresh).Any(m=>m.Name=="IsNearBlackLightedFrame"), "real acquisition IL gates detection on candidate brightness");
        MethodInfo ready = form.GetMethod("WaitSingleRunLightReady", BindingFlags.Instance | BindingFlags.NonPublic);
        Check(Calls(ready).Any(m=>m.Name=="get_BytesToWrite"), "real light readiness waits for transmit queue");
        foreach (var assembly in new[]{vision, app})
            foreach (var reference in assembly.GetReferencedAssemblies().Where(r => r.Name == "CommonCls" || r.Name == "xbVP_Control" || r.Name == "PipeChanel"))
            {
                var actual = AssemblyName.GetAssemblyName(Path.Combine(output, reference.Name + ".dll"));
                Check(reference.Version == actual.Version, assembly.GetName().Name + " reference " + reference.Name + "=" + actual.Version);
            }
        Console.WriteLine("TOTAL " + count + " real assembly checks PASS; no device or production process started");
    }
}
