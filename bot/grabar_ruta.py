"""Graba la ruta del heroe leyendo pos.json hasta que se abre el stash.

Uso: python grabar_ruta.py [salida.json] [timeout_s]
Guarda todas las muestras (t,x,y,z,rot,montado) y los puntos de paso simplificados.
"""
import json
import math
import os
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import juego  # noqa: E402

GAME = juego.carpeta()
POS = os.path.join(GAME, "hlx", "config", "mod-utils", "pos.json")


def leer():
    try:
        with open(POS, "r", encoding="utf-8") as f:
            return json.load(f)
    except (OSError, ValueError):
        return None


def main():
    salida = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "ruta.json")
    timeout = float(sys.argv[2]) if len(sys.argv) > 2 else 300
    muestras = []
    t0 = time.time()
    ultimo_frame = None
    inicio_mov = None
    while time.time() - t0 < timeout:
        p = leer()
        if p and p.get("enMundo") and p.get("frame") != ultimo_frame:
            ultimo_frame = p.get("frame")
            m = {"t": round(time.time() - t0, 2), "x": p["x"], "y": p["y"], "z": p["z"],
                 "rot": p["rot"], "montado": p.get("montado")}
            if muestras and inicio_mov is None:
                d = math.hypot(m["x"] - muestras[0]["x"], m["y"] - muestras[0]["y"])
                if d > 0.5:
                    inicio_mov = m["t"]
            muestras.append(m)
            if p.get("stashAbierto"):
                print("stash abierto, fin")
                break
        time.sleep(0.05)
    # puntos de paso: uno cada ~4 unidades recorridas y siempre el ultimo
    puntos = []
    for m in muestras:
        if not puntos or math.hypot(m["x"] - puntos[-1]["x"], m["y"] - puntos[-1]["y"]) >= 4:
            puntos.append({"x": m["x"], "y": m["y"], "z": m["z"]})
    if muestras:
        u = muestras[-1]
        if puntos[-1]["x"] != u["x"] or puntos[-1]["y"] != u["y"]:
            puntos.append({"x": u["x"], "y": u["y"], "z": u["z"]})
    with open(salida, "w", encoding="utf-8") as f:
        json.dump({"inicioMovimiento": inicio_mov, "puntos": puntos, "muestras": muestras}, f, indent=1)
    print(f"{len(muestras)} muestras, {len(puntos)} puntos -> {salida}")


if __name__ == "__main__":
    main()
