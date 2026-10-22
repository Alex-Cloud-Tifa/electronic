from source_methods import ROOT,mask_code
p=ROOT/'VisionApplication/FrmMainUIExtention.cs'
s=p.read_text(encoding='utf-8-sig')
start=s.index('                    else if (cup.p_VPPRTP.iXBType == 0)')
m=mask_code(s);a=m.index('{',start);b=a+1;depth=1
while depth:
    depth+=(m[b]=='{')-(m[b]=='}');b+=1
s=s[:start]+s[b:]
s=s.replace('        CogFindLineEditV2 cflV2;\n','')
s=s.replace('        private async void btLocateEdgeSet_Click(object sender, EventArgs e)\n        {',
'''        private async void btLocateEdgeSet_Click(object sender, EventArgs e)
        {
            int jobIndex;
            if (!TryGetSelectedPMAJob("精确定位设置", out jobIndex)) return;''')
p.write_text(s,encoding='utf-8-sig',newline='\r\n')
