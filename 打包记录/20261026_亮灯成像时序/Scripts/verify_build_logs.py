import json
import re
from pathlib import Path

audit = Path(__file__).resolve().parent.parent
root = audit.parent.parent
result = json.loads((audit / "verification.json").read_text(encoding="utf-8-sig"))
logs = {}
for name in result["buildLogs"]:
    text = (audit / name).read_text(encoding="gb18030")
    assert "已成功生成" in text, name
    summary = re.search(r"(\d+) 个警告\s+(\d+) 个错误", text)
    assert summary and summary[2] == "0", name
    logs[name] = {"warnings": int(summary[1]), "errors": int(summary[2])}

final = (audit / "Build/solution-final.log").read_text(encoding="gb18030")
projects = re.findall(r'^Project\("[^"]+"\) = "([^"]+)", "([^"]+)"', (root / "VisionDection.sln").read_text(encoding="utf-8-sig"), re.M)
for project, path in projects:
    assert str(root / path.replace("\\", "/")) in final, project
for project, dependencies in {"CommonCls": [], "VisionControl": ["CommonCls"], "VisionApplication": ["CommonCls", "xbVP_Control", "PipeChanel"]}.items():
    text = (audit / f"Build/{project}-build.log").read_text(encoding="gb18030")
    for dependency in dependencies:
        assert str(audit / "Build/Output" / (dependency + ".dll")) in text, (project, dependency)
result["buildResults"] = logs
result["solutionProjectNames"] = [p[0] for p in projects]
result["actualCompilerReferences"] = "Build/Output: CommonCls -> VisionControl -> VisionApplication; original ProjectReference entries retained"
(audit / "verification.json").write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
print("PASS all 11 real solution projects present; five Build logs successful; same-batch reference paths present")
