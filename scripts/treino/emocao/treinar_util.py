"""Contas do treino que não precisam do torch (usadas por treinar.py e pelas bancadas no .venv-medidas)."""


def relativa_referencia(c, fala, ref, tom_fala, tom_ref):
    """Curva da fala relativa à referência do par (ver `tons` em montar_pares); None se faltar medida."""
    if not c:
        return c
    d_st = (tom_fala["normal"] - tom_ref["med"]) if tom_fala and tom_ref and tom_ref.get("med") is not None else None
    d_db = (fala["db"] - ref["db"]) if fala.get("db") is not None and ref.get("db") is not None else None
    if d_st is None or d_db is None:
        return c
    return {**c, "st": [None if v is None else v + d_st for v in c["st"]], "db": [None if v is None else v + d_db for v in c["db"]]}


def com_qualidade(c, qual_fala, qual_ref):
    """v14: a curva `c` com a qualidade da voz da fala (qualidade.py) relativa às medianas da referência do par."""
    if not c or not qual_fala or not qual_ref or not qual_ref.get("med"):
        return c
    med = qual_ref["med"]
    return {**c, **{k: [None if v is None or med.get(k) is None else round(v - med[k], 2) for v in qual_fala[k]]
                    for k in ("incl", "hnr", "trem")}}
