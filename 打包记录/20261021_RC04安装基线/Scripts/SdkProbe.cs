using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Collections.Generic;
public static class SdkProbe {
 [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr LoadLibraryEx(string path,IntPtr reserved,uint flags);
 [DllImport("kernel32.dll", CharSet=CharSet.Ansi, SetLastError=true)] static extern IntPtr GetProcAddress(IntPtr module,string name);
 [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint GetVersion();
 public static int Main(string[] args) {
  try {
   if(args.Length==3 && args[0]=="--exports") {
    Assembly a=Assembly.LoadFile(Path.GetFullPath(args[1]));
    SortedSet<string> exports=new SortedSet<string>(StringComparer.Ordinal);
    foreach(Type t in a.GetTypes()) foreach(MethodInfo m in t.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance|BindingFlags.DeclaredOnly)) {
     DllImportAttribute attr=(DllImportAttribute)Attribute.GetCustomAttribute(m,typeof(DllImportAttribute));
     if(attr!=null && string.Equals(Path.GetFileName(attr.Value),"MvCameraControl.dll",StringComparison.OrdinalIgnoreCase)) exports.Add(string.IsNullOrEmpty(attr.EntryPoint)?m.Name:attr.EntryPoint);
    }
    if(exports.Count<10) throw new Exception("Unexpected wrapper export count: "+exports.Count);
    File.WriteAllLines(args[2],exports); Console.WriteLine("WrapperExports="+exports.Count); return 0;
   }
   if(args.Length!=2) throw new ArgumentException("SdkProbe <native DLL> <required exports file>");
   string dll=Path.GetFullPath(args[0]);
   IntPtr module=LoadLibraryEx(dll,IntPtr.Zero,8); // dependencies resolve relative to the selected runtime directory
   if(module==IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),"LoadLibraryEx failed: "+dll);
   try {
    int count=0;
    foreach(string raw in File.ReadAllLines(args[1])) {
     string name=raw.Trim(); if(name.Length==0) continue;
     if(GetProcAddress(module,name)==IntPtr.Zero) throw new EntryPointNotFoundException(name);
     count++;
    }
    IntPtr versionPtr=GetProcAddress(module,"MV_CC_GetSDKVersion");
    if(versionPtr==IntPtr.Zero) throw new EntryPointNotFoundException("MV_CC_GetSDKVersion");
    uint version=((GetVersion)Marshal.GetDelegateForFunctionPointer(versionPtr,typeof(GetVersion)))();
    Console.WriteLine("SdkVersion="+((version>>24)&255)+"."+((version>>16)&255)+"."+((version>>8)&255)+"."+(version&255));
    Console.WriteLine("VerifiedExports="+count); Console.WriteLine("NativePath="+dll);
    Console.WriteLine("Boundary=Version and exports only; no enumeration, connection, acquisition or camera parameter writes.");
   } finally { FreeLibrary(module); }
   return 0;
  } catch(Exception ex) { Console.Error.WriteLine(ex.ToString()); return 1; }
 }
}
