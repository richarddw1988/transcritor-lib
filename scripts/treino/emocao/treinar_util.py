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
