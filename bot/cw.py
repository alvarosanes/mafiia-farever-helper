"""Manda un comando al mod Mod Utils (mod-utils) y espera su resultado.

Uso:
  python cw.py ping
  python cw.py personajes
  python cw.py crear_alt
  python cw.py entrar nombre=111
  python cw.py borrar_alts
  python cw.py salir
  python cw.py equipar_montura
  python cw.py sacar_alijo
  python cw.py abrir_alijo
  python cw.py cerrar_propuesta
  python cw.py devolver_alijo
  python cw.py estado_heroe
  python cw.py ruta            (recorre hlx/config/mod-utils/ruta.json)
  python cw.py parar_ruta
  python cw.py interactuar     (como la tecla de interactuar)
  python cw.py elegir_dialogo opcion=Bank
  python cw.py montar          (habilidad de montura, como Left Shift)
"""
import json
import os
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import juego  # noqa: E402

GAME = juego.carpeta()
DIR = os.path.join(GAME, "hlx", "config", "mod-utils")
EVENTOS = os.path.join(DIR, "eventos.jsonl")
COMANDO = os.path.join(DIR, "comando.json")


def _tam():
    try:
        return os.path.getsize(EVENTOS)
    except OSError:
        return 0


def leer_eventos_desde(pos):
    """Devuelve (eventos nuevos, nueva posicion)."""
    try:
        with open(EVENTOS, "r", encoding="utf-8") as f:
            f.seek(pos)
            datos = f.read()
            nueva = f.tell()
    except OSError:
        return [], pos
    eventos = []
    for linea in datos.splitlines():
        try:
            eventos.append(json.loads(linea))
        except ValueError:
            pass
    return eventos, nueva


def enviar(accion, timeout=30.0, **args):
    """Escribe el comando y espera el evento 'resultado' con su id.
    Devuelve el dict 'datos' del resultado, o None si no llega a tiempo."""
    cid = int(time.time() * 1000) % 2_000_000_000
    pos = _tam()
    cmd = {"id": cid, "accion": accion}
    cmd.update(args)
    tmp = COMANDO + ".tmp"
    with open(tmp, "w", encoding="utf-8") as f:
        json.dump(cmd, f)
    os.replace(tmp, COMANDO)
    fin = time.time() + timeout
    while time.time() < fin:
        evs, pos = leer_eventos_desde(pos)
        for e in evs:
            if e.get("tipo") == "resultado" and e.get("datos", {}).get("id") == cid:
                return e["datos"]
        time.sleep(0.1)
    return None


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        return
    accion = sys.argv[1]
    args = dict(a.split("=", 1) for a in sys.argv[2:] if "=" in a)
    r = enviar(accion, **args)
    if r is None:
        print("Sin respuesta (el juego esta abierto? el mod cargado?)")
        sys.exit(1)
    print(("OK  " if r.get("ok") else "FALLO  ") + accion + "  " + str(r.get("detalle", "")))
    sys.exit(0 if r.get("ok") else 2)


if __name__ == "__main__":
    main()
