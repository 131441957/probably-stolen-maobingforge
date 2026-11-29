"""从反编译源码静态生成原版 NPC 带货表 → Data/vanilla_stock.json
（运行时不解析 IL，零风险；IL 只作兜底）
"""
import io, json, os, re

SRC = r"E:\可能是偷的\decomp\AssemblyCSharp\Assembly-CSharp\StoreClientList.cs"
OUT = r"E:\可能是偷的\projects\MaoBingForge\Data\vanilla_stock.json"

text = io.open(SRC, encoding="utf-8").read()

# 按方法切块：public static StoreClient CreateXxx(...)
pattern = re.compile(r"public static StoreClient (Create\w+)\([^)]*\)\s*\{", re.M)
starts = [(m.group(1), m.end()) for m in pattern.finditer(text)]

result = {}
for i, (name, body_start) in enumerate(starts):
    end = starts[i + 1][1] if i + 1 < len(starts) else len(text)
    body = text[body_start:end]

    m_id = re.search(r'\.identifier\s*=\s*"([^"]+)"', body)
    if not m_id:
        continue
    npc_id = m_id.group(1)

    items = re.findall(r'AddDirectSellingItemToTable\(\s*"([^"]+)"', body)
    if not items:
        continue

    seen = result.setdefault(npc_id, [])
    for it in items:
        if it not in seen:
            seen.append(it)

os.makedirs(os.path.dirname(OUT), exist_ok=True)
io.open(OUT, "w", encoding="utf-8", newline="\n").write(
    json.dumps({"version": 1, "stock": result}, ensure_ascii=False, indent=2)
)
print("npc:", len(result), "items:", sum(len(v) for v in result.values()))
for k in list(result)[:5]:
    print(" ", k, result[k])
