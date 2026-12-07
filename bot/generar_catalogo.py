"""Genera bot/catalogo.json a partir de out/pak/data.cdb.

Alijos de nivel 35 con la mecanica "propone 2, eliges 1" (equipo y armas), clases,
piezas por alijo y lo que se puede sortear en cada una. Reglas sacadas del codigo del juego
(ent.Hero.makeLootItem, HInfusion.canBeInfused / pickInfusionBonusStat):
  - Solo las ARMADURAS (tipo que hereda de Armor) con rareza >= Item_InfusionMinRarity (Epic)
    y faccion reciben bonus de infusion y pueden salir Prismatic (Item_PrismaticChance).
    El bonus es uno de InfusionBonus menos los secundarios de grupo 3 que ya trae la pieza.
  - Las ARMAS (tipo que hereda de Weapon) no tienen bonus ni Prismatic: sortean su rareza
    con rarity.props.generationChance del nivel, limitada por gainItem.rarity del alijo.
"""
import json
import os
import sys

AQUI = os.path.dirname(os.path.abspath(__file__))
CDB = os.path.join(AQUI, "..", "out", "pak", "data.cdb")
SALIDA = os.path.join(AQUI, "catalogo.json")

# Rift_Gear_Cache_35 (Chaotic Gear Cache II Raro) quitado: sus piezas son Raras, sin bonus ni Prismatic.
ALIJOS = ["HM_Gear_Cache_35", "HM_Demon_Cache_35",
          "HM_Weapon_Cache_35", "Rift_Weapon_Cache_35"]
BASE = {"Fig": "Fighter", "Ass": "Assassin", "Wiz": "Wizard", "Cle": "Cleric"}
BONUS = {
    "CritChanceRating": "Critical",
    "FervorRating": "Fervor",
    "ArmorPenetrationRating": "Armor Pen.",
    "SpellPenetrationRating": "Magic Pen.",
}
RAREZA = ["Common", "Uncommon", "Rare", "Epic", "Legendary"]
TIPOS = ["Head", "Shoulders", "Chest", "Back", "Hands", "Waist", "Legs", "Feet", "GearTrinket"]


def componentes(ref):
    if ref in BASE.values():
        return [ref]
    return [BASE[ref[i:i + 3]] for i in range(0, len(ref), 3) if ref[i:i + 3] in BASE]


def main():
    with open(CDB, encoding="utf-8") as f:
        d = json.load(f)
    S = {s["name"]: s for s in d["sheets"]}
    apt = {l["id"]: l for l in S["aptitude"]["lines"]}
    loot = {l["id"]: l for l in S["lootTable"]["lines"]}
    items = {l["id"]: l for l in S["item"]["lines"]}
    tipos = {l["id"]: l for l in S["itemType"]["lines"]}
    rarezas = {l["id"]: l for l in S["rarity"]["lines"]}
    const = {l["id"]: l.get("v") for l in S["constant"]["lines"]}
    rareza_infusion = const["Item_InfusionMinRarity"]["other"]["rarity"]
    prob_prismatic = const["Item_PrismaticChance"]["float"]

    def hereda(tipo, base):
        t = tipo
        while t:
            if t == base:
                return True
            t = tipos.get(t, {}).get("inherit")
        return False

    clases = [{"id": apt[k]["name"], "apt": k} for k in ["Wizard", "Fighter", "Assassin", "Cleric"]]
    nombre_clase = {c["apt"]: c["id"] for c in clases}

    def rareza_ok(r, minima):
        return not minima or RAREZA.index(r) >= RAREZA.index(minima)

    def secundarios(it):
        out = set()
        for a in it.get("aptitudes", []):
            ref = a["ref"]
            for c in (componentes(ref) or [ref]):
                for s in apt.get(c, {}).get("atbScaling", []):
                    if s.get("statGroup") != 3:
                        continue
                    cond = s.get("conds", {})
                    facs = [x["ref"] for x in cond.get("factions", [])]
                    if facs and it.get("faction") not in facs:
                        continue
                    if not rareza_ok(it.get("rarity", "Common"), cond.get("minRarity")):
                        continue
                    out.add(s["endAtb"])
        return out

    infusion = [s["endAtb"] for s in apt["InfusionBonus"]["atbScaling"]]

    def texto(l):
        t = l.get("texts") or {}
        n = t.get("name") if isinstance(t, dict) else None
        if isinstance(n, dict):
            n = n.get("v")
        return n or l.get("name") or l["id"]

    # ---- stats de una pieza, portado de HItem.generateItemAffixes / computeAtbScaling /
    # HAttributes.getAtbLevelScaling / getResistanceLevelScaling y Gear.getInfusionBonusAffix
    atbs = S["attribute"]["lines"]
    atb_idx = {l["id"]: i for i, l in enumerate(atbs)}
    atb_by = {l["id"]: l for l in atbs}
    ccat = {}
    for l in S["constant"]["lines"]:
        v = l.get("v") or {}
        ccat[l["id"]] = v.get("float", v.get("floats", v))
    bounds = [x["v"] for x in ccat["GearStatsRatio_Scaling_Bounds"]]
    early_max = ccat["LevelScalingFormula_EarlyMaxLevel"]
    bi_scale = ccat["GearStats_BiAptitudesScale"]
    res_formula = [x["v"] for x in ccat["ResistanceScalableReductionFormula"]]
    inf_ratio = ccat["Item_InfusionBonusRatio"]
    flawless_bonus = ccat["Item_FlawlessILevelBonus"]

    def level_scaling(idx, lvl, start, end, armor_red=-1.0):
        if idx in (23, 24):  # Armor / MagicArmor: getResistanceLevelScaling
            r = armor_red if idx == 23 else -1.0
            if not r >= 0:
                return 0.0
            return (-res_formula[0] * r - res_formula[1] * lvl * r) / (r - 1)
        if start < 1e-10 or end == 0:
            return 0.0
        return start * ((end / start) ** (1.0 / (early_max - 1))) ** (lvl - 1)

    def type_ratio(tipo, rareza, grupo):
        t = tipos.get(tipo, {})
        ar = t.get("atbRatio") or {}
        clave = ["primary", "vitality", "armor", "ratings"][grupo] if grupo in (0, 1, 2, 3) else None
        v = ar.get(clave, 0) if clave else 0
        for rr in (t.get("props") or {}).get("rarities") or []:
            if rr.get("rarity") == rareza and grupo in (0, 1):
                v = (rr.get("atbRatio") or {}).get(clave, v)
        return v or 0

    def compute(it, ilevel, lista, por_aptitudes, armor_red):
        if not lista:
            return 0.0
        lvl = ilevel * 0.1
        end_atb = lista[0]["endAtb"]
        overall = level_scaling(0, lvl, bounds[0], bounds[1])
        start = sum(s["start"] for s in lista) / len(lista)
        end = sum(s["end"] for s in lista) / len(lista)
        v = level_scaling(atb_idx.get(end_atb, -1), lvl, start, end, armor_red)
        if not lista[0].get("gearOnly"):
            v *= overall
        grupo = lista[0].get("statGroup", 0)
        if por_aptitudes:
            n = len(it.get("aptitudes", []))
            if n >= 2:
                v = v * bi_scale if (n == 2 and grupo == 0) else v / n
        if round(v) <= 0:
            return 0.0
        return v * type_ratio(it.get("type"), it.get("rarity", "Common"), grupo)

    def escalas_esperadas(it):
        rar = it.get("rarity", "Common")
        n = len(it.get("aptitudes", []))
        out = []
        for a in it.get("aptitudes", []):
            for s in apt.get(a["ref"], {}).get("atbScaling", []):
                g = s.get("statGroup", 0)
                if rar == "Uncommon" and ((g == 1 and n > 1) or (g == 0 and n == 1)):
                    continue
                cond = s.get("conds", {})
                if not rareza_ok(rar, cond.get("minRarity")):
                    continue
                facs = [x["ref"] for x in cond.get("factions", [])]
                if facs and it.get("faction") not in facs:
                    continue
                out.append(s)
        return out

    def stats_de(it, ilevel):
        """[(atributo, valor)] como HItem.generateItemAffixes."""
        esc = escalas_esperadas(it)
        reds = [apt.get(a["ref"], {}).get("props", {}).get("armorReduction", 0) or 0 for a in it.get("aptitudes", [])]
        armor_red = sum(reds) / len(reds) if reds else 0.0
        grupos = {}
        for s in esc:
            grupos.setdefault(s["endAtb"], []).append(s)
        res = {}
        for end_atb, lista in grupos.items():
            v = compute(it, ilevel, lista, True, armor_red)
            if v == 0:
                continue
            parcial = {}
            for s in lista:
                k = s.get("sourceAtb") or end_atb
                parcial[k] = parcial.get(k, 0) + v
            for k, val in parcial.items():
                if k != end_atb:
                    sc = next((x for x in atb_by[end_atb].get("scaling", []) if x["attribute"] == k), None)
                    if sc:
                        val = val / sc["scale"]
                res[k] = res.get(k, 0) + round(val)
        orden = {0: 0, 1: 1, 2: 2, 3: 3}
        grupo_de = {s.get("sourceAtb") or s["endAtb"]: s.get("statGroup", 0) for s in esc}
        return sorted(res.items(), key=lambda kv: (orden.get(grupo_de.get(kv[0], 9), 9), atb_idx.get(kv[0], 999)))

    def bonus_de(it, ilevel, stat):
        lista = [s for s in apt["InfusionBonus"]["atbScaling"] if s["endAtb"] == stat]
        return round(inf_ratio * compute(it, ilevel, lista, False, 0.0))

    def nombre_atb(a):
        return texto(atb_by[a]) if a in atb_by else a

    def rarezas_arma(nivel, minima, maxima):
        """Probabilidad de cada rareza para un arma (ent.Hero.makeLootItem)."""
        tabla = []
        for r in RAREZA:
            if minima and RAREZA.index(r) < RAREZA.index(minima):
                continue
            if maxima and RAREZA.index(r) > RAREZA.index(maxima):
                continue
            for g in (rarezas[r].get("props", {}).get("generationChance") or []):
                if g["minLevel"] <= nivel <= g["maxLevel"]:
                    tabla.append((r, g["chance"]))
        total = sum(c for _, c in tabla)
        if total <= 0:
            return []
        leg = dict(tabla).get("Legendary", 0)
        p_leg = leg / total
        resto = [(r, c) for r, c in tabla if r != "Legendary"]
        tot_resto = sum(c for _, c in resto)
        out = [{"id": r, "prob": round((1 - p_leg) * c / tot_resto, 4)} for r, c in resto if c > 0]
        if leg > 0:
            out.append({"id": "Legendary", "prob": round(p_leg, 4)})
        return out

    alijos = []
    for aid in ALIJOS:
        a = items[aid]
        g = a["props"]["gainItem"]
        nivel = g["levelRange"]["max"]
        rg = g.get("rarity") or {}
        piezas = []
        hay_armas = False
        for e in loot[g["lootTable"]]["loot"]:
            it = items.get(e["item"])
            if not it:
                continue
            cls = []
            for x in it.get("aptitudes", []):
                cls += [nombre_clase[c] for c in componentes(x["ref"])]
            if not cls:  # p. ej. abalorios con aptitud "Crit": valen para todas
                cls = [c["id"] for c in clases]
            tipo = it.get("type")
            arma = hereda(tipo, "Weapon")
            armadura = hereda(tipo, "Armor")
            infusionable = armadura and rareza_ok(it.get("rarity", "Common"), rareza_infusion) and bool(it.get("faction"))
            sec = secundarios(it)
            p = {
                "id": it["id"],
                "nombre": it.get("texts", {}).get("name", it["id"]),
                "tipo": tipo,
                "categoria": "arma" if arma else ("armadura" if armadura else "otro"),
                "faccion": it.get("faction"),
                "afinidad": it.get("affinity"),
                "rareza": it.get("rarity"),
                "clases": sorted(set(cls)),
                "secundario": sorted(sec),
                "bonus": [b for b in infusion if b not in sec] if infusionable else [],
                "prismatic": infusionable,
            }
            # stats tal y como los genera el juego (iLevel = nivel*10 + bonus de rareza; Flawless +10)
            if not arma:
                il = nivel * 10 + (rarezas.get(it.get("rarity", "Common"), {}).get("props", {}).get("iLevelBonus") or 0)
                p["iLevel"] = il
                p["stats"] = [[nombre_atb(a), v] for a, v in stats_de(it, il)]
                p["statsFlawless"] = [[nombre_atb(a), v] for a, v in stats_de(it, il + flawless_bonus)]
                if infusionable:
                    p["bonusVal"] = {b: bonus_de(it, il, b) for b in p["bonus"]}
                    p["bonusValFlawless"] = {b: bonus_de(it, il + flawless_bonus, b) for b in p["bonus"]}
            if arma:
                hay_armas = True
                p["rarezas"] = rarezas_arma(nivel, rg.get("min"), rg.get("max"))
            piezas.append(p)
        piezas.sort(key=lambda p: (TIPOS.index(p["tipo"]) if p["tipo"] in TIPOS else 50, p["tipo"], p["nombre"]))
        alijos.append({
            "id": aid,
            "nombre": a["texts"]["name"],
            "descripcion": a["texts"].get("flavorDesc", ""),
            "rareza": a.get("rarity"),
            "tipo": "armas" if hay_armas else "equipo",
            "nivel": [g["levelRange"]["min"], g["levelRange"]["max"]],
            "tablaBotin": g["lootTable"],
            "piezas": piezas,
        })

    # textos tal y como salen en el juego (para la app)
    usados_tipo = {p["tipo"] for a in alijos for p in a["piezas"]} | set(TIPOS)
    usados_fac = {p["faccion"] for a in alijos for p in a["piezas"] if p["faccion"]}
    usados_afi = {p["afinidad"] for a in alijos for p in a["piezas"] if p["afinidad"]}
    atb = {l["id"]: l for l in S["attribute"]["lines"]}
    fac = {l["id"]: l for l in S["faction"]["lines"]}
    afi = {l["id"]: l for l in S["affinity"]["lines"]}
    nombres = {
        "bonus": {b: texto(atb[b]) for b in infusion if b in atb},
        "rarezas": {r: texto(rarezas[r]) for r in RAREZA},
        "tipos": {t: texto(tipos[t]) for t in usados_tipo if t in tipos},
        "facciones": {f: texto(fac[f]) for f in usados_fac if f in fac},
        "afinidades": {a: texto(afi[a]) for a in usados_afi if a in afi},
    }

    cat = {
        "nombres": nombres,
        "clases": [c["id"] for c in clases],
        "bonus": [{"id": k, "nombre": v} for k, v in BONUS.items()],
        "probPrismatic": prob_prismatic,
        "tipos": TIPOS,
        "alijos": alijos,
    }
    with open(SALIDA, "w", encoding="utf-8") as f:
        json.dump(cat, f, ensure_ascii=False, indent=1)
    for a in alijos:
        print(a["id"], "|", a["nombre"], "|", a["tipo"], "|", len(a["piezas"]), "piezas")


if __name__ == "__main__":
    sys.exit(main())
