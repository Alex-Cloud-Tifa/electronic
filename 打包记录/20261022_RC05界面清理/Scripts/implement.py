from source_methods import ROOT,AUDIT,methods,mask_code
import re,json
APP=ROOT/'VisionApplication'
def read(name): return (APP/name).read_text(encoding='utf-8-sig')
def write(name,text): (APP/name).write_text(text,encoding='utf-8-sig',newline='\r\n')
def replace_method(s,name,new):
    found=[m for m in methods(s) if m['name']==name]
    if len(found)!=1: raise RuntimeError(f'{name}: expected one method, got {len(found)}')
    m=found[0]; return s[:m['start']]+new.rstrip()+s[m['end']:]
def inject(s,name,statement):
    found=[m for m in methods(s) if m['name']==name]
    if len(found)!=1: raise RuntimeError(name)
    m=found[0];i=s.index('{',m['start'])+1
    return s[:i]+'\n            '+statement+'\n'+s[i:]

# Refuse runtime-only hiding or textual edits of generated designer files.
designer=read('FrmMainUI.designer.cs')
removed=set(json.loads((AUDIT/'remove-controls.json').read_text(encoding='utf-8')))
remaining=[n for n in removed if re.search(r'\bthis\.'+n+r'\b',designer)]
if remaining: raise RuntimeError('Finish actual designer deletion first: '+','.join(remaining))

sources={n:read(n) for n in ['FrmMainUI.cs','FrmMain_Laser.cs','FrmMainUIExtention.cs']}
old_designer=(AUDIT/'Before/VisionApplication/FrmMainUI.designer.cs').read_text(encoding='utf-8-sig')
old_events=set();current_events=set()
for control,event,handler in re.findall(r'this\.(\w+)\.(\w+)\s*\+=\s*new\s+[\w.]+\(this\.(\w+)\)',old_designer):
    (old_events if control in removed else current_events).add(handler)
delete_names=old_events-current_events
all_removed=[]
for name,s in sources.items():
    doomed=[]
    for m in methods(s):
        old_line=s[:m['start']].count('\n')+1
        exclusive_helper=name=='FrmMain_Laser.cs' and ((2953<=old_line<=3380) or (3394<=old_line<4843 and m['name']!='UpdateButtonStyle'))
        if m['name'] in delete_names or exclusive_helper or m['name'] in ['InitParamUIWithCardSwitch','CaptureCrossImage','CaliperControlVisSet']:
            doomed.append(m)
    for m in reversed(doomed): s=s[:m['start']]+s[m['end']:];all_removed.append(name+'::'+m['name'])
    sources[name]=s

s=sources['FrmMain_Laser.cs']
s=s.replace('            if (jobIndex >= 0 && jobIndex < 2)\n                InitParamUIWithCardSwitch();','')
pattern=r'                    if \(received\.ind3 == 1\)[\s\S]*?CaptureCrossImage\(\);\n                    }'
s,count=re.subn(pattern,'',s,count=1)
if count!=1: raise RuntimeError('Expected calibration-only laser response branch')
s=replace_method(s,'InitParamUI','''        private void InitParamUI()
        {
            initializingParameterUi = true;
            try
            {
                UpdateCamParam2UI();
                cup.p_VPPRTP.iXBType = 1;
                rdBT_Caliper.Checked = true;
                cmbCLPEdgeLeft.SelectedIndex = 0;
                ViewLayout();
                SyncCurrentCardSelection(true);
                toolBtSta_MarkAfterLocated.Checked = rts.onLS.bLock;
            }
            finally { initializingParameterUi = false; }
            if (rts.initStatus.bVPPInit && IsValidSinglePMAJob(iJobIndex))
                rdBT_FindLine_Click(null, null);
        }''')
s=inject(s,'TryGetSelectedPMAJob','if (!EnsureBusinessReady(operation)) { jobIndex = iJobIndex; return false; }')
s=inject(s,'RunOneTimeForFace','if (!EnsureBusinessReady("单工位检测")) return;')
sources['FrmMain_Laser.cs']=s

s=sources['FrmMainUIExtention.cs']
s=re.sub(r'^\s*rdBT_FindLine\.(?:Visible|Enabled) = (?:true|false);[^\n]*\n','\n',s,flags=re.M)
s=s.replace('            CaliperControlVisSet(1);\n','')
s=inject(s,'cmbCLPEdgeLeft_SelectedIndexChanged','if (initializingParameterUi) return;')
s=replace_method(s,'UpdateUIFromCLPParam','''        private bool UpdateUIFromCLPParam(calipFindLineParam cflParam)
        {
            try
            {
                decimal lenTh = (decimal)cflParam.dRes1;
                if (lenTh < nudLenTh.Minimum || lenTh > nudLenTh.Maximum)
                    throw new InvalidOperationException($"当前Job的lenTh={lenTh}超出界面可显示范围");
                nudLenTh.Value = lenTh;
                cmbCLPPol.SelectedIndex = cflParam.bPolarity;
                selectedSecondEdgePolarity = cflParam.iCaliperNum;
                nudCLPEdgeThre.Value = Math.Max((decimal)cflParam.dThre, 1);
                nudCLPRad.Value = Math.Max((decimal)cflParam.iRadius, 1);
                return true;
            }
            catch (Exception ex)
            {
                operLog.strOperEvent = "获取边缘定位参数";
                operLog.iEventStatus = -1;
                operLog.strFailReason = ex.ToString();
                AddLog();
                return false;
            }
        }''')
s=replace_method(s,'UpdateCLPParamFromUI','''        private bool UpdateCLPParamFromUI(ref calipFindLineParam cflParam)
        {
            try
            {
                cflParam.bPolarity = cmbCLPPol.SelectedIndex;
                cflParam.iCaliperNum = selectedSecondEdgePolarity;
                cflParam.dThre = (double)nudCLPEdgeThre.Value;
                cflParam.iRadius = (int)nudCLPRad.Value;
                cflParam.dRes1 = (double)nudLenTh.Value;
                return true;
            }
            catch (Exception ex)
            {
                operLog.strOperEvent = "修改边缘定位参数";
                operLog.iEventStatus = -1;
                operLog.strFailReason = ex.ToString();
                AddLog();
                return false;
            }
        }''')
sources['FrmMainUIExtention.cs']=s

s=sources['FrmMainUI.cs']
s=s.replace('private Protect mPasswordFile = new Protect(ApplicationPaths.AuthorizationFile);','private Protect mPasswordFile;')
s=s.replace('            tabControl1.TabPages.Remove(tabPageBase); // 主界面不显示未使用的模板匹配参数页\n            ApplicationPaths.PrepareMachineData();\n            InitUserParam();',
'''            BuildCurrentUI();
            SetBusinessControlsEnabled(false, "未授权，请通过管理菜单进行软件授权。");''')
if 'TabPages.Remove(tabPageBase)' in s: raise RuntimeError('Constructor replacement failed')
insert=s.index('        private void InitializeIOFeedbackMenu()')
s=s[:insert]+(AUDIT/'Scripts/CurrentUiStartup.txt').read_text(encoding='utf-8')+'\n\n'+s[insert:]
s=replace_method(s,'FrmMainUI_Load',(AUDIT/'Scripts/StartupLoad.txt').read_text(encoding='utf-8'))
s=inject(s,'SaveUserParam','if (!parametersLoaded) return;')
s=inject(s,'QueueStatisticsSnapshot','if (!parametersLoaded) return;')
s=inject(s,'FrmMainUI_FormClosing','''if (!parametersLoaded)
            {
                timer1.Stop();
                if (vpWin != null) vpWin.Close(false);
                return;
            }''')
s=inject(s,'tabControl1_Selecting','if (!businessInitialized || vpWin == null) { e.Cancel = true; return; }')
s=s.replace('            QueueStatisticsSnapshot(false);\n            if (iProcess < 100 || vpWin == null)',
'''            if (!businessInitialized) return;
            QueueStatisticsSnapshot(false);
            if (iProcess < 100 || vpWin == null)''')
for name in ['btFun_Click','toolBt_Preview_Click','toolBt_Cam_Click','menuCam_Cap_Click','ExeIOTrig','RunContinue','RunCont','PeviewOneImage','RunOneTimeThread','RunContinuousThread','SwitchInferenceModel']:
    if name=='RunOneTimeThread':
        # Both real run entry overloads must enforce the same authorization/initialization guard.
        selected=[m for m in methods(s) if m['name']==name]
        for m in reversed(selected):
            i=s.index('{',m['start'])+1
            s=s[:i]+'\n            if (!EnsureBusinessReady("运行检测")) return;\n'+s[i:]
    else: s=inject(s,name,'if (!EnsureBusinessReady("功能操作")) return;')
s=inject(s,'TryConnectCameras','if (!EnsureBusinessReady(operation)) return false;')
s=inject(s,'InitSerial','if (!parametersLoaded || !rts.initStatus.bModelRoleCert || rts.iModelRole < 0) return;')
s=s.replace('            TipInfo();\n        }\n\n        private void menuTask_PreView_Click',
'''            SetBusinessControlsEnabled(businessInitialized && rts.initStatus.bModelRoleCert && rts.iModelRole >= 0,
                "授权状态已变更，请完成首次密码设置并重启软件。");
            if (parametersLoaded) TipInfo();
        }

        private void menuTask_PreView_Click''')
# Reuse the prebuilt shell. No second control, stale display, or implicit VPP load in Load.
s=s.replace('''                    if (bReLoad)
                    {
                        vpWin.ReLoadVisionControl(strVPPFile);
                    }
                    else
                        this.vpWin = new VisionControl.VisionControl(strVPPFile);''',
'''                    vpWin.ReLoadVisionControl(strVPPFile);''')
s=s.replace('                this.vpWin = new VisionControl.VisionControl();','                // Keep the existing display shell when the VPP is missing.')
s=s.replace('''                    this.splitContainer2.Panel1.Controls.Add(this.vpWin);
                    /*this.vpWin.Dock''','''                    /*this.vpWin.Dock''')
# Remove state owned exclusively by the discarded calibration/parameter pages, retaining the two PMA tools.
for field in ['pmaParam','dCalibPoint','dCalibPointIm','dCalibPointLaser','cbp','cr','featurePointNum']:
    active=mask_code(s+'\n'+sources['FrmMain_Laser.cs']+'\n'+sources['FrmMainUIExtention.cs'])
    if len(re.findall(r'\b'+field+r'\b',active))==1:
        s=re.sub(r'^        private [^\n]*\b'+field+r'\b[^\n]*\n','',s,flags=re.M)
sources['FrmMainUI.cs']=s
for name,s in sources.items():
    leaked=[n for n in removed if re.search(r'\b'+n+r'\b',mask_code(s))]
    if leaked: raise RuntimeError(name+' still references '+','.join(leaked))
for name,s in sources.items(): write(name,s)

vc=ROOT/'VisionControl/VisionControl.cs'
s=vc.read_text(encoding='utf-8-sig')
s=s.replace('        public VisionControl()','''        private readonly bool initializeOnLoad = true;

        public VisionControl(bool initializeOnLoad)
        {
            this.initializeOnLoad = initializeOnLoad;
            InitializeComponent();
        }

        public VisionControl()''',1)
s=s.replace('        private void VisionControl_Load(object sender, EventArgs e)\n        {','''        private void VisionControl_Load(object sender, EventArgs e)
        {
            if (!initializeOnLoad)
            {
                initVar();
                return;
            }''',1)
vc.write_text(s,encoding='utf-8-sig',newline='\r\n')
(AUDIT/'removed-source-methods.json').write_text(json.dumps(sorted(all_removed),ensure_ascii=False,indent=2),encoding='utf-8')
print(f'Removed {len(all_removed)} exclusive legacy methods; startup, display shell and business guards updated.')
