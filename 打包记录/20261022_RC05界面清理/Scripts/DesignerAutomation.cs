using System;
using System.IO;
using System.Threading;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Runtime.InteropServices;
using EnvDTE;
using Microsoft.VisualStudio.Shell.Interop;
[ComImport, Guid("61D9C50C-4AAD-3539-AF82-4F36C19D77C8"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface IContainerAutomation
{
    void Add(IComponent component);
    void Add(IComponent component,string name);
    object Components { [return:MarshalAs(UnmanagedType.Interface)] get; }
    void Remove(IComponent component);
}
public static class DesignerAutomation
{
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags,uint dx,uint dy,uint data,UIntPtr extra);
    public static void Probe(string audit, bool apply)
    {
        DTE dte=null;
        using (var log=new StreamWriter(Path.Combine(audit,"designer-typed.log"),false))
        {
            log.AutoFlush=true;
            try
            {
                dte=(DTE)Activator.CreateInstance(Type.GetTypeFromProgID("VisualStudio.DTE.18.0"));
                dte.SuppressUI=true;
                dte.UserControl=true;
                dte.MainWindow.Visible=apply;
                log.WriteLine("DTE="+dte.Version);
                dte.Solution.Open(@"E:\jieyawenjian\VB_Det\VisionDection.sln");
                System.Threading.Thread.Sleep(15000);
                log.WriteLine("Projects="+dte.Solution.Projects.Count);
                var item=dte.Solution.FindProjectItem(@"E:\jieyawenjian\VB_Det\VisionApplication\FrmMainUI.cs");
                log.WriteLine("Item="+item.Name);
                var win=item.Open(EnvDTE.Constants.vsViewKindDesigner);
                win.Activate();
                System.Threading.Thread.Sleep(20000);
                log.WriteLine("Window="+win.Caption);
                object obj=win.Object;
                log.WriteLine("Object="+(obj==null?"null":obj.GetType().FullName));
                var host=obj as IDesignerHost;
                if (host==null) throw new Exception("No IDesignerHost exposed");
                log.WriteLine("Root="+host.RootComponentClassName);
                var container=(IContainerAutomation)host.Container;
                object references=container.Components;
                log.WriteLine("References="+(references==null?"null":references.GetType().FullName));
                if (references!=null) {
                    log.WriteLine("Count="+references.GetType().InvokeMember("Count",System.Reflection.BindingFlags.GetProperty,null,references,new object[0]));
                    foreach(var name in new[]{"tabPageBase","tabPageCalib","tabPageEdge","rdBT_FindLine","rdBT_Caliper"}) {
                        object component=references.GetType().InvokeMember("Item",System.Reflection.BindingFlags.GetProperty,null,references,new object[]{name});
                        log.WriteLine(name+"="+(component==null?"null":component.GetType().FullName));
                        var ic=component as IComponent;
                        if(ic!=null) log.WriteLine("Site="+ic.Site.Name);
                    }
                }
                if (apply) {
                    win.Visible=true;
                    win.Activate();
                    host.Activate();
                    System.Threading.Thread.Sleep(5000);
                    dte.ExecuteCommand("View.DocumentOutline","");
                    System.Threading.Thread.Sleep(2000);
                    var screen=System.Windows.Automation.AutomationElement.FromHandle((IntPtr)dte.MainWindow.HWnd);
                    var bounds=screen.Current.BoundingRectangle;
                    using(var bitmap=new System.Drawing.Bitmap((int)bounds.Width,(int)bounds.Height)) {
                        using(var graphics=System.Drawing.Graphics.FromImage(bitmap))graphics.CopyFromScreen((int)bounds.X,(int)bounds.Y,0,0,bitmap.Size);
                        bitmap.Save(Path.Combine(audit,"visual-studio-designer.png"));
                    }
                    using(var tree=new StreamWriter(Path.Combine(audit,"visual-studio-uia.txt"))) {
                        foreach(System.Windows.Automation.AutomationElement element in screen.FindAll(System.Windows.Automation.TreeScope.Descendants,System.Windows.Automation.Condition.TrueCondition)) {
                            try { tree.WriteLine(element.Current.ControlType.ProgrammaticName+"|"+element.Current.AutomationId+"|"+element.Current.Name); }catch{}
                        }
                    }
                    var outline=dte.Windows.Item(EnvDTE.Constants.vsWindowKindDocumentOutline);
                    var outlineElement=System.Windows.Automation.AutomationElement.FromHandle(ToHandle(outline.HWnd));
                    using(var tree=new StreamWriter(Path.Combine(audit,"outline-uia.txt"))) {
                        foreach(System.Windows.Automation.AutomationElement element in outlineElement.FindAll(System.Windows.Automation.TreeScope.Descendants,System.Windows.Automation.Condition.TrueCondition)) {
                            try { tree.WriteLine(element.Current.ControlType.ProgrammaticName+"|"+element.Current.AutomationId+"|"+element.Current.Name); }catch{}
                        }
                    }
                    log.WriteLine("Outline="+(outline.Object==null?"null":outline.Object.GetType().FullName));
                    var hierarchyObject=outline.Object as UIHierarchy;
                    log.WriteLine("Outline hierarchy="+(hierarchyObject==null?"null":hierarchyObject.UIHierarchyItems.Count.ToString()));
                    if(hierarchyObject!=null)DumpHierarchy(hierarchyObject.UIHierarchyItems,log,0);
                    foreach(string name in new[]{"tabPageBase","tabPageEdge","tabPageCalib","rdBT_FindLine","cmbCLPPol2","nudCLPRemovePoint","nudCLPCaliperNum","label70","label56","label62"}) {
                        references=container.Components;
                        var component=references.GetType().InvokeMember("Item",System.Reflection.BindingFlags.GetProperty,null,references,new object[]{name}) as IComponent;
                        if(component==null) { log.WriteLine("Already removed="+name);continue; }
                        System.Windows.Automation.AutomationElement target=null;
                        for(int pass=0;pass<8;pass++) {
                            bool expanded=false;
                            foreach(System.Windows.Automation.AutomationElement node in outlineElement.FindAll(System.Windows.Automation.TreeScope.Descendants,new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty,System.Windows.Automation.ControlType.TreeItem))) {
                                object expansion;
                                if(node.TryGetCurrentPattern(System.Windows.Automation.ExpandCollapsePattern.Pattern,out expansion)) {
                                    var expandable=(System.Windows.Automation.ExpandCollapsePattern)expansion;
                                    if(expandable.Current.ExpandCollapseState==System.Windows.Automation.ExpandCollapseState.Collapsed) { expandable.Expand();expanded=true; }
                                }
                            }
                            if(!expanded)break;
                        }
                        foreach(System.Windows.Automation.AutomationElement element in outlineElement.FindAll(System.Windows.Automation.TreeScope.Descendants,new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty,System.Windows.Automation.ControlType.TreeItem))) {
                            if(element.Current.Name.StartsWith(name+"  ",StringComparison.Ordinal)) { target=element;break; }
                        }
                        if(target==null)throw new Exception("Outline component not found: "+name);
                        var selected=(System.Windows.Automation.SelectionItemPattern)target.GetCurrentPattern(System.Windows.Automation.SelectionItemPattern.Pattern);
                        selected.Select();
                        target.SetFocus();
                        SetForegroundWindow(ToHandle(dte.MainWindow.HWnd));
                        object scrolling;
                        if(target.TryGetCurrentPattern(System.Windows.Automation.ScrollItemPattern.Pattern,out scrolling))
                            ((System.Windows.Automation.ScrollItemPattern)scrolling).ScrollIntoView();
                        System.Threading.Thread.Sleep(500);
                        var point=target.GetClickablePoint();
                        SetCursorPos((int)point.X,(int)point.Y);
                        mouse_event(2,0,0,0,UIntPtr.Zero);
                        mouse_event(4,0,0,0,UIntPtr.Zero);
                        System.Threading.Thread.Sleep(500);
                        if(!selected.Current.IsSelected)throw new Exception("Outline selection did not match "+name);
                        log.WriteLine("Designer outline Edit.Delete="+target.Current.Name);
                        win.Activate();
                        System.Threading.Thread.Sleep(1000);
                        log.WriteLine("Active designer="+dte.ActiveWindow.Caption);
                        log.WriteLine("Delete available="+dte.Commands.Item("Edit.Delete",0).IsAvailable);
                        dte.ExecuteCommand("Edit.Delete","");
                        System.Threading.Thread.Sleep(1000);
                        references=container.Components;
                        if(references.GetType().InvokeMember("Item",System.Reflection.BindingFlags.GetProperty,null,references,new object[]{name})!=null)throw new Exception("Designer did not delete "+name);
                        item.Save("");
                        log.WriteLine("Saved by WinForms designer="+name);
                    }
                    log.WriteLine("Designer deletion completed");
                    /*var serviceProvider=(Microsoft.VisualStudio.OLE.Interop.IServiceProvider)dte;
                    Guid service=typeof(SVsShellMonitorSelection).GUID, iid=typeof(IVsMonitorSelection).GUID;
                    IntPtr servicePointer;
                    Marshal.ThrowExceptionForHR(serviceProvider.QueryService(ref service,ref iid,out servicePointer));
                    var monitor=(IVsMonitorSelection)Marshal.GetObjectForIUnknown(servicePointer);
                    Marshal.Release(servicePointer);
                    {
                        foreach(string name in new[]{"tabPageBase","tabPageEdge","tabPageCalib","rdBT_FindLine","cmbCLPPol2","nudCLPRemovePoint","nudCLPCaliperNum","label70","label56","label62"}) {
                            references=container.Components;
                            var component=references.GetType().InvokeMember("Item",System.Reflection.BindingFlags.GetProperty,null,references,new object[]{name}) as IComponent;
                            if(component==null) { log.WriteLine("Already removed="+name); continue; }
                            win.Activate();
                            IntPtr hierarchy,selectionPointer;uint itemId;IVsMultiItemSelect multi;
                            Marshal.ThrowExceptionForHR(monitor.GetCurrentSelection(out hierarchy,out itemId,out multi,out selectionPointer));
                            if(hierarchy!=IntPtr.Zero)Marshal.Release(hierarchy);
                            if(selectionPointer==IntPtr.Zero)throw new Exception("No active designer selection container");
                            var selection=(ISelectionContainer)Marshal.GetObjectForIUnknown(selectionPointer);
                            Marshal.Release(selectionPointer);
                            Marshal.ThrowExceptionForHR(selection.SelectObjects(1,new object[]{component},0));
                            object[] selected=new object[1];
                            Marshal.ThrowExceptionForHR(selection.GetObjects(2,1,selected));
                            var selectedComponent=selected[0] as IComponent;
                            if(selectedComponent==null || selectedComponent.Site.Name!=name)throw new Exception("Designer selection mismatch: "+name);
                            log.WriteLine("Designer Edit.Delete="+name);
                            dte.ExecuteCommand("Edit.Delete","");
                            System.Threading.Thread.Sleep(500);
                            references=container.Components;
                            if(references.GetType().InvokeMember("Item",System.Reflection.BindingFlags.GetProperty,null,references,new object[]{name})!=null)throw new Exception("Designer did not delete "+name);
                        }
                    }
                    item.Save("");
                    log.WriteLine("Saved by Visual Studio WinForms designer");
                    references=container.Components;
                    log.WriteLine("RemainingCount="+references.GetType().InvokeMember("Count",System.Reflection.BindingFlags.GetProperty,null,references,new object[0]));*/
                }
            }
            catch(Exception ex) { log.WriteLine(ex); throw; }
            finally { if (dte!=null) dte.Quit(); }
        }
    }
    static void DumpHierarchy(UIHierarchyItems items,StreamWriter log,int depth) {
        foreach(UIHierarchyItem item in items) {
            log.WriteLine(new string(' ',depth)+item.Name);
            DumpHierarchy(item.UIHierarchyItems,log,depth+1);
        }
    }
    static IntPtr ToHandle(object value) { return value is IntPtr ? (IntPtr)value : new IntPtr(Convert.ToInt64(value)); }
}
