"""Localiza la carpeta de Farever (la que tiene Farever.exe).

Orden:
  1. bot/juego.json {"juego": "..."}  (lo escribe la app; campo manual en Ajustes)
  2. Steam: registro (SteamPath / InstallPath) + todas las bibliotecas de libraryfolders.vdf,
     buscando appmanifest_3672400.acf (Farever) y su installdir
  3. Ruta por defecto de Steam
"""
import json
import os
import re

AQUI = os.path.dirname(os.path.abspath(__file__))
CONFIG = os.path.join(AQUI, "juego.json")
APP_ID = "3672400"
POR_DEFECTO = r"C:\Program Files (x86)\Steam\steamapps\common\Farever"


def es_juego(carpeta):
    return bool(carpeta) and os.path.isfile(os.path.join(carpeta, "Farever.exe"))


def _steam_raices():
    raices = []
    try:
        import winreg
        for raiz, clave, valor in (
            (winreg.HKEY_CURRENT_USER, r"Software\Valve\Steam", "SteamPath"),
            (winreg.HKEY_LOCAL_MACHINE, r"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
            (winreg.HKEY_LOCAL_MACHINE, r"SOFTWARE\Valve\Steam", "InstallPath"),
        ):
            try:
                with winreg.OpenKey(raiz, clave) as k:
                    raices.append(os.path.normpath(winreg.QueryValueEx(k, valor)[0]))
            except OSError:
                pass
    except ImportError:
        pass
    raices.append(r"C:\Program Files (x86)\Steam")
    vistas, out = set(), []
    for r in raices:
        if r.lower() not in vistas:
            vistas.add(r.lower())
            out.append(r)
    return out


def _bibliotecas(steam):
    libs = [steam]
    try:
        with open(os.path.join(steam, "steamapps", "libraryfolders.vdf"), encoding="utf-8", errors="replace") as f:
            for m in re.finditer(r'"path"\s+"([^"]+)"', f.read()):
                libs.append(os.path.normpath(m.group(1).replace("\\\\", "\\")))
    except OSError:
        pass
    return libs


def detectar():
    """Busca Farever en las bibliotecas de Steam. Devuelve la carpeta o None."""
    for steam in _steam_raices():
        for lib in _bibliotecas(steam):
            apps = os.path.join(lib, "steamapps")
            nombre = "Farever"
            try:
                with open(os.path.join(apps, "appmanifest_%s.acf" % APP_ID), encoding="utf-8", errors="replace") as f:
                    m = re.search(r'"installdir"\s+"([^"]+)"', f.read())
                    if m:
                        nombre = m.group(1)
            except OSError:
                pass
            c = os.path.join(apps, "common", nombre)
            if es_juego(c):
                return c
    return None


def carpeta():
    try:
        with open(CONFIG, encoding="utf-8") as f:
            c = json.load(f).get("juego", "")
        if es_juego(c):
            return c
    except (OSError, ValueError, AttributeError):
        pass
    return detectar() or POR_DEFECTO


if __name__ == "__main__":
    print(carpeta())
