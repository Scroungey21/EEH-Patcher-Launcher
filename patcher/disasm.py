import dnfile
from dncil.cil.body import CilMethodBody
from dncil.cil.body.reader import CilMethodBodyReaderBase
from dncil.clr.token import Token, StringToken

PATH = r"D:\Downloads\Elements Epic Heroes - Steam Copy\epic_Data\Managed\Assembly-CSharp.dll.orig"
pe = dnfile.dnPE(PATH)
md = pe.net.mdtables

class Reader(CilMethodBodyReaderBase):
    def __init__(self, pe, rva):
        self.pe = pe
        self.rva = rva
        self.offset = pe.get_offset_from_rva(rva)

    def read(self, n):
        data = self.pe.get_data(self.rva, n)
        self.rva += n
        self.offset = self.pe.get_offset_from_rva(self.rva)
        return data

    def tell(self):
        return self.offset

    def seek(self, offset):
        self.offset = offset
        self.rva = self.pe.get_rva_from_offset(offset)
        return self.offset

def get_row(table_name, idx1based):
    table = getattr(md, table_name)
    return table.rows[idx1based - 1]

def name_of(row, attr="Name"):
    v = getattr(row, attr)
    return v.value if hasattr(v, "value") else v

def resolve_token(tok):
    val = tok.value if hasattr(tok, 'value') else int(tok)
    table_id = (val >> 24) & 0xFF
    row_idx = val & 0x00FFFFFF
    TABLE_MAP = {
        0x01: "TypeRef", 0x02: "TypeDef", 0x04: "Field", 0x06: "MethodDef",
        0x0A: "MemberRef", 0x1B: "TypeSpec", 0x2B: "MethodSpec",
    }
    tname = TABLE_MAP.get(table_id)
    if tname is None:
        return f"<0x{val:08x}>"
    try:
        row = get_row(tname, row_idx)
    except Exception as e:
        return f"<{tname}#{row_idx} err={e}>"

    if tname == "MemberRef":
        nm = name_of(row)
        cls = row.Class
        cls_name = "?"
        try:
            cls_name = name_of(cls.row)
        except Exception:
            pass
        return f"MemberRef:{cls_name}.{nm}"
    if tname == "TypeRef":
        return f"TypeRef:{name_of(row)}"
    if tname == "TypeDef":
        return f"TypeDef:{name_of(row)}"
    if tname == "MethodDef":
        return f"MethodDef:{name_of(row)}"
    if tname == "Field":
        return f"Field:{name_of(row)}"
    if tname == "TypeSpec":
        return f"TypeSpec:#{row_idx}"
    if tname == "MethodSpec":
        return f"MethodSpec:#{row_idx}"
    return f"{tname}#{row_idx}"

def resolve_string(tok):
    idx = (tok.value if hasattr(tok, 'value') else int(tok)) & 0x00FFFFFF
    try:
        s = pe.net.user_strings.get(idx)
        return s.value if hasattr(s, "value") else str(s)
    except Exception as e:
        return f"<string err {e}>"

def disasm(type_name, method_name):
    for t in md.TypeDef.rows:
        tname = name_of(t, "TypeName")
        if tname != type_name:
            continue
        for mi in t.MethodList:
            m = mi.row
            mname = name_of(m)
            if mname != method_name:
                continue
            if m.Rva == 0:
                print(f"{type_name}.{method_name}: (no body / abstract / extern)")
                return
            body = CilMethodBody(Reader(pe, m.Rva))
            print(f"\n=== {type_name}.{method_name}  (RVA=0x{m.Rva:X}, {len(body.instructions)} instructions) ===")
            for insn in body.instructions:
                op = insn.opcode.name
                operand = insn.operand
                extra = ""
                if isinstance(operand, StringToken):
                    extra = f'  ; "{resolve_string(operand)}"'
                elif isinstance(operand, Token):
                    extra = "  ; " + resolve_token(operand)
                print(f"  IL_{insn.offset:04X}: {op:15s} {str(operand):30s}{extra}")
            return
    print(f"{type_name}.{method_name}: TYPE NOT FOUND")

targets = [
    ("ChooseHeroMenu", "Start"),
    ("ChooseHeroMenu", "OnPlayClick"),
    ("ChooseHeroMenu", "OnConnectSuccess"),
    ("ChooseHeroMenu", "ShowChooseLeader"),
    ("ChooseHeroMenu", "ShowEnterName"),
    ("ChooseHeroMenu", "ShowLoginSection"),
    ("ChooseHeroMenu", "SetStateAndUpdateView"),
    ("ChooseHeroMenu", "PickHero"),
    ("ChooseHeroMenu", "OnPickHero"),
    ("ChooseHeroMenu", "Connect"),
    ("ChooseHeroMenu", "StartConnectIfCan"),
]

for tn, mn in targets:
    try:
        disasm(tn, mn)
    except Exception as e:
        print(f"{tn}.{mn}: ERROR {e}")
        import traceback
        traceback.print_exc()
