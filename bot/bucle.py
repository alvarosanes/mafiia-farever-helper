"""Bucle completo de reroll de alijos (propone 2, eliges 1) con alts desechables.

Uso:
  python bucle.py [--max N]       hace hasta N intentos (por defecto 1; 0 = sin limite)
  python bucle.py --max-min M     para tras M minutos (entre intentos)
  python bucle.py --continuar     el primer intento sigue con el alt que ya esta en el mundo
  python bucle.py --auto-borrar   rotacion: borra el alt mas antiguo cuando hay 2+ (autorizado)
  python bucle.py --reintentos K  si un intento falla ANTES de sacar el alijo, reintenta (K seguidos)
  python bucle.py --borrar        borra los alts 111-444 (SOLO tras confirmarlo el usuario)
  python bucle.py --wifi          modo Wifi (mod 0.21): saca, abre y devuelve el cache desde el
                                  spawn, sin montura, ruta ni banco. Si devolver a distancia falla,
                                  lo devuelve por la ruta de siempre.

Objetivos: bot/objetivos.json (lo escribe el panel) -> {"alijo","clase","piezas":[{id,bonus[],prismatic}]}
Si no existe se usa config.json del mod (objetivos/bonus/requierePrismatic).

Cada intento:
  seleccion -> (borrar el alt mas antiguo) -> crear alt -> entrar (el mod cierra lore, monta y
  arranca la ruta) -> Guild Merchant -> Bank -> sacar alijo -> abrir -> leer propuesta
  -> sin objetivo: cerrar sin elegir -> Bank otra vez -> devolver alijo -> salir

Codigos de salida:
  0  intentos terminados sin objetivo (o parada pedida)
  10 HAY OBJETIVO: la ventana de eleccion queda abierta, elige tu
  20 los 4 alts existen: hay que borrar (confirmacion del usuario)
  1  error (el mensaje dice en que paso)
Para parar limpio entre intentos: crea el archivo bot/PARAR.
Estado en vivo para el panel: bot/estado_bot.json
"""
import json
import os
import sys
import time

AQUI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, AQUI)
import cw  # noqa: E402

ALTS = ["111", "222", "333", "444"]
REGISTRO = os.path.join(AQUI, "intentos.jsonl")
PARAR = os.path.join(AQUI, "PARAR")
OBJETIVOS = os.path.join(AQUI, "objetivos.json")
ESTADO = os.path.join(AQUI, "estado_bot.json")
CONFIG = os.path.join(cw.DIR, "config.json")
BLOQUEO = os.path.join(AQUI, "ALIJO_FUERA")
ROTAR = False  # se activa con --auto-borrar
WIFI = False   # se activa con --wifi: stash a distancia, sin ruta


class Fallo(Exception):
    pass


class FalloGrave(Fallo):
    """Fallo que nunca se reintenta (alijo fuera del stash, servidor rechaza, alt no-alt...)."""


# ---------------- estado en vivo ----------------

ESTADO_ACTUAL = {}


def estado(**kw):
    ESTADO_ACTUAL.update(kw)
    ESTADO_ACTUAL["actualizado"] = time.time()
    tmp = ESTADO + ".tmp"
    try:
        with open(tmp, "w", encoding="utf-8") as f:
            json.dump(ESTADO_ACTUAL, f, ensure_ascii=False)
        os.replace(tmp, ESTADO)
    except OSError:
        pass


def fase(txt):
    estado(fase=txt, faseDesde=time.time())


def log(msg):
    print(time.strftime("%H:%M:%S ") + msg, flush=True)


# ---------------- objetivos ----------------

def leer_objetivos():
    """Devuelve {"alijo","clase","piezas":[{id,bonus,prismatic}]} desde objetivos.json
    o, si no existe, convertido desde config.json del mod."""
    try:
        with open(OBJETIVOS, encoding="utf-8") as f:
            o = json.load(f)
        o.setdefault("piezas", [])
        return o
    except (OSError, ValueError):
        pass
    with open(CONFIG, encoding="utf-8") as f:
        c = json.load(f)
    ids = [s.strip() for s in c.get("objetivos", "").split(",") if s.strip()]
    bonus = [c["bonus"]] if c.get("bonus") else []
    pr = bool(c.get("requierePrismatic"))
    return {"alijo": c.get("alijo", ""), "clase": c.get("clase", ""),
            "piezas": [{"id": i, "bonus": bonus, "prismatic": pr} for i in ids]}


ANOMALIAS = os.path.join(AQUI, "anomalias.jsonl")
_CATALOGO = None


def anomalia(it, alijo):
    """Texto si el item contradice las reglas sacadas de los archivos del juego
    (bonus de infusion que la pieza no deberia poder tener, o pieza que no esta en el alijo).
    '' si todo cuadra."""
    global _CATALOGO
    if _CATALOGO is None:
        try:
            with open(os.path.join(AQUI, "catalogo.json"), encoding="utf-8") as f:
                _CATALOGO = json.load(f)
        except (OSError, ValueError):
            _CATALOGO = {}
    alijos = _CATALOGO.get("alijos", [])
    if not alijos:
        return ""
    propias = [a for a in alijos if a["id"] == alijo] or alijos
    pieza = next((p for a in propias for p in a["piezas"] if p["id"] == it.get("id")), None)
    if pieza is None:
        return "pieza que no esta en la tabla de botin de " + (alijo or "el alijo")
    b = it.get("bonus")
    if b and b not in pieza["bonus"]:
        if not pieza["bonus"]:
            return "bonus " + b + " en una pieza que no deberia tener bonus de infusion"
        return "bonus " + b + " fuera de reglas (posibles: " + ", ".join(pieza["bonus"]) + ")"
    if it.get("prismatic") and not pieza.get("prismatic", True):
        return "prismatic en una pieza que no deberia poder serlo"
    r = it.get("rareza")
    if r and pieza.get("rarezas") and r not in [x["id"] for x in pieza["rarezas"]]:
        return "rareza " + r + " fuera de reglas (posibles: " + ", ".join(x["id"] for x in pieza["rarezas"]) + ")"
    return ""


RAREZAS = ["Common", "Uncommon", "Rare", "Epic", "Legendary"]


def evaluar(it, obj):
    """('objetivo'|'cerca'|'') para un item de la propuesta.
    cerca = la pieza buscada que solo falla en el bonus de infusion: si se pidio Prismatic,
    tiene que haber salido Prismatic (sin Prismatic no cuenta como casi). En armas, la pieza
    buscada sin la rareza minima."""
    for p in obj.get("piezas", []):
        if p.get("id") != it.get("id"):
            continue
        bonus_ok = not p.get("bonus") or it.get("bonus") in p["bonus"]
        pris_ok = not p.get("prismatic") or it.get("prismatic")
        rmin = p.get("rarezaMin")
        r = it.get("rareza")
        if rmin and not r:
            # mod antiguo sin rareza: no se puede comprobar, se para por si acaso
            rar_ok = True
        else:
            rar_ok = not rmin or (r in RAREZAS and rmin in RAREZAS and RAREZAS.index(r) >= RAREZAS.index(rmin))
        if bonus_ok and pris_ok and rar_ok:
            return "objetivo"
        # casi: todo bien menos el bonus (equipo) o la rareza (armas)
        return "cerca" if pris_ok and (not bonus_ok or not rar_ok) else ""
    return ""


# ---------------- comandos ----------------

def esperar(tipo, desde, timeout, filtro=None):
    """Espera un evento de tipo `tipo` (o lista de tipos) escrito despues de `desde`."""
    tipos = tipo if isinstance(tipo, (list, tuple)) else [tipo]
    fin = time.time() + timeout
    pos = desde
    while time.time() < fin:
        evs, pos = cw.leer_eventos_desde(pos)
        for e in evs:
            if e.get("tipo") in tipos and (filtro is None or filtro(e.get("datos", {}))):
                return e
        time.sleep(0.1)
    return None


EXTRA = {}  # alijo/clase que se mandan con cada comando (mod 0.18 los aplica sin reiniciar)


def cmd(accion, timeout=30, obligatorio=True, callar_fallo=False, **kw):
    """callar_fallo: no apunta el fallo en el log (reintentos rapidos que se esperan)."""
    args = dict(EXTRA)
    args.update(kw)
    r = cw.enviar(accion, timeout=timeout, **args)
    ok = bool(r and r.get("ok"))
    det = str(r.get("detalle", "")) if r else "sin respuesta"
    if ok or not callar_fallo:
        log(("  ok    " if ok else "  FALLO ") + accion + ("  " + det if det else ""))
    if obligatorio and not ok:
        raise Fallo(accion + ": " + det)
    return ok, det


def escena():
    ok, det = cmd("ping", timeout=10, obligatorio=False)
    if not ok:
        raise FalloGrave("el mod no responde (juego abierto?)")
    return det


MAX_PERSONAJES = 8   # data.cdb: ServerSettings.Account_MaxCharacters
HUECOS_ALTS = 2      # la rotacion mantiene el alt anterior mientras crea el siguiente


def comprobar_huecos(lista_p):
    """Para con un mensaje claro si la cuenta no deja sitio para los alts."""
    otros = [p for p in lista_p if p not in alts_borrables(lista_p)]
    if MAX_PERSONAJES - len(otros) < HUECOS_ALTS:
        raise FalloGrave(
            f"Faltan huecos de personaje: tienes {len(otros)} personajes que no son alts y la cuenta "
            f"admite {MAX_PERSONAJES}. El bot necesita {HUECOS_ALTS} huecos libres: borra o libera "
            f"alguno (como mucho {MAX_PERSONAJES - HUECOS_ALTS} personajes propios).")
    if not ROTAR and len(lista_p) >= MAX_PERSONAJES:
        raise FalloGrave(f"La cuenta esta llena ({MAX_PERSONAJES} personajes): no se puede crear el alt.")


def personajes():
    _, det = cmd("personajes")
    return json.loads(det) if det else []


def ir_a_seleccion():
    if escena() == "seleccion_personaje":
        return
    ok, det = cmd("estado_heroe")
    est = json.loads(det)
    if est.get("enMundo") and not est.get("esAlt"):
        raise FalloGrave("estas en el mundo con un personaje que no es alt (" + str(est.get("nombre")) + "); no salgo")
    fase("Volviendo a la selección")
    desde = cw._tam()
    cmd("salir")
    if not esperar("personajes", desde, 60):
        raise Fallo("no he vuelto a la seleccion de personaje")
    time.sleep(ESPERA_MENU)


def es_dialogo(d):
    return d.get("tipo") == "ui.win.DialogBar"


def abrir_banco():
    """Habla con el NPC y elige Bank. En vez de pausas fijas espera a los eventos del
    mod: la ventana de dialogo (DialogBar) y luego stash_abierto."""
    desde = cw._tam()
    # a veces el NPC aun no es interactuable al llegar: se reintenta unos segundos
    for i in range(15):
        ok, _ = cmd("interactuar", obligatorio=(i == 14), callar_fallo=(i < 14))
        if ok:
            break
        time.sleep(0.4)
    if not esperar("ventana", desde, 6, es_dialogo):
        raise Fallo("no se ha abierto el dialogo del NPC")
    # la ventana acaba de crearse: si aun no tiene opciones se reintenta enseguida
    for i in range(10):
        ok, _ = cmd("elegir_dialogo", obligatorio=(i == 9), callar_fallo=(i < 9), opcion="DialogBank")
        if ok:
            break
        time.sleep(0.2)
    if not esperar("stash_abierto", desde, 10):
        raise Fallo("el banco no se ha abierto")
    time.sleep(0.3)


def alts_borrables(lista_p):
    """Alts que el mod aceptaria borrar: nombre exacto de ALTS y nivel <= 5."""
    return [p for p in lista_p if p.get("nombre") in ALTS and int(p.get("nivel", 99)) <= 5]


def siguiente_nombre(lista_p):
    """Siguiente nombre libre en la rotacion 111 -> 222 -> 333 -> 444 -> 111,
    a partir del alt creado mas recientemente."""
    usados = {p["nombre"] for p in lista_p}
    alts = alts_borrables(lista_p)
    inicio = 0
    if alts:
        ultimo = max(alts, key=lambda p: int(p["heroID"]))["nombre"]
        inicio = ALTS.index(ultimo) + 1
    for i in range(len(ALTS)):
        cand = ALTS[(inicio + i) % len(ALTS)]
        if cand not in usados:
            return cand
    return None


ALIJO_FUERA = False  # True entre sacar_alijo y devolver_alijo: un fallo ahi nunca se reintenta

# Pausa tras cada cambio de pantalla del menu (antes 2 s fijos). Las peticiones al servidor
# siguen respetando su cooldown: el mod espera REQUEST_COOLDOWN entre borrados.
ESPERA_MENU = 0.5

FASES = {}  # segundos desde el inicio del intento en que acaba cada fase (se guarda en el registro)
T_INTENTO = [0.0]


def esperar_en_mundo(timeout=120):
    """Sin 'preparar' no hay evento 'preparado': se pregunta al mod hasta que el alt esta en el mundo."""
    fin = time.time() + timeout
    while time.time() < fin:
        ok, det = cmd("estado_heroe", obligatorio=False, callar_fallo=True)
        try:
            est = json.loads(det) if ok else {}
        except ValueError:
            est = {}
        if est.get("enMundo"):
            if not est.get("esAlt"):
                raise FalloGrave("he entrado con un personaje que no es alt (" + str(est.get("nombre")) + ")")
            return est
        time.sleep(0.3)
    raise Fallo("el alt no ha llegado al mundo")


def sacar_wifi():
    """Saca el cache a distancia. Mientras el stash aun no ha llegado al cliente el mod
    responde 'remoto: ...' sin enviar nada al servidor: eso se reintenta. Un rechazo del
    servidor nunca se reintenta."""
    global ALIJO_FUERA
    fin = time.time() + 15
    while True:
        ok, det = cmd("sacar_alijo", obligatorio=False, callar_fallo=True, remoto="1")
        if ok:
            log("  ok    sacar_alijo (wifi)  " + det)
            ALIJO_FUERA = True
            estado(alijoFuera=True)
            return
        if det == "el stash no esta abierto":
            # mod anterior a 0.21: ignora remoto=1 y no ha pedido nada al servidor
            raise FalloGrave("Wifi necesita el mod 0.21: cierra el juego y pulsa «Actualizar mod» en la app")
        if not det.startswith("remoto:"):
            # el servidor ha contestado que no (o no ha contestado): el cache puede estar fuera
            ALIJO_FUERA = True
            estado(alijoFuera=True)
            raise FalloGrave("Wifi: el servidor no deja sacar el cache a distancia (" + det + "). Apaga Wifi en Ajustes.")
        if time.time() > fin:
            raise Fallo("Wifi: el stash no ha llegado (" + det + ")")
        time.sleep(0.3)


def devolver_wifi():
    """Devuelve el cache a distancia; si falla, por la ruta de siempre (montura, ruta, banco)."""
    ok, det = cmd("devolver_alijo", obligatorio=False, remoto="1")
    if ok:
        return
    log("  Wifi: no se ha podido devolver a distancia (" + det + "); voy al banco")
    fase("Devolviendo por el banco")
    cmd("equipar_montura", timeout=30)
    time.sleep(1.5)
    for i in range(3):
        ok, _ = cmd("montar", timeout=20, obligatorio=(i == 2))
        if ok:
            break
        time.sleep(2)
    time.sleep(1)
    desde = cw._tam()
    cmd("ruta")
    e = esperar(["ruta_fin", "ruta_parada"], desde, 150)
    if e is None or e["tipo"] != "ruta_fin":
        raise Fallo("ruta hacia el banco: " + (json.dumps(e["datos"]) if e else "sin noticias"))
    abrir_banco()
    cmd("devolver_alijo")


def marca(nombre):
    FASES[nombre] = round(time.time() - T_INTENTO[0], 1)


def intento(n, continuar=False):
    global ALIJO_FUERA
    log(f"=== intento {n}{' (continuando con el alt actual)' if continuar else ''} ===")
    t_intento = time.time()
    T_INTENTO[0] = t_intento
    FASES.clear()
    estado(intento=n, intentoDesde=t_intento)
    obj = leer_objetivos()
    if obj.get("alijo"):
        EXTRA["alijo"] = obj["alijo"]
    if obj.get("clase"):
        EXTRA["clase"] = obj["clase"]

    if continuar:
        _, det = cmd("estado_heroe")
        est = json.loads(det)
        if not (est.get("enMundo") and est.get("esAlt")):
            raise FalloGrave("--continuar necesita estar en el mundo con un alt")
        alt = est.get("nombre")
        estado(alt=alt)
    else:
        ir_a_seleccion()
        lista_p = personajes()
        estado(alts=[p["nombre"] for p in alts_borrables(lista_p)])
        comprobar_huecos(lista_p)
        if ROTAR:
            # Rotacion: si hay 2+ alts, se borra el mas antiguo (ya usado y con el alijo
            # devuelto) antes de crear el siguiente. Un solo borrado por vuelta.
            alts = alts_borrables(lista_p)
            if len(alts) >= 2:
                viejo = min(alts, key=lambda p: int(p["heroID"]))
                fase(f"Borrando {viejo['nombre']}")
                t0 = time.time()
                ok, det = cmd("borrar_alt", timeout=60, obligatorio=False, heroID=viejo["heroID"])
                if not ok and "rechazado" in det:
                    raise FalloGrave("el servidor ha rechazado el borrado; espera unos minutos antes de seguir")
                lista_p = personajes()
                if any(p["heroID"] == viejo["heroID"] for p in lista_p):
                    raise FalloGrave("no se ha borrado " + viejo["nombre"] + ": " + det)
                log(f"  borrado {viejo['nombre']} en {time.time() - t0:.1f} s")
                marca("borrado")
            nombre = siguiente_nombre(lista_p)
            if nombre is None:
                raise FalloGrave("no hay nombre libre para el alt")
        else:
            nombres = [p.get("nombre") for p in lista_p]
            if not [a for a in ALTS if a not in nombres]:
                return "borrar", None
            nombre = ""

        # crear
        fase(f"Creando {nombre or 'alt'}")
        desde = cw._tam()
        _, alt = cmd("crear_alt", timeout=60, **({"nombre": nombre} if nombre else {}))
        estado(alt=alt)
        if not esperar("personajes", desde, 60, lambda d: any(p.get("nombre") == alt for p in d.get("lista", []))):
            raise Fallo("el alt " + alt + " no aparece en la lista")
        marca("creado")
        time.sleep(ESPERA_MENU)

        if WIFI:
            # Wifi: entrar sin preparar (ni montura ni ruta) y esperar a estar en el mundo
            fase(f"Entrando con {alt}")
            cmd("entrar", nombre=alt)
            esperar_en_mundo()
            marca("en_mundo")
        else:
            # entrar: el mod hace solo lore -> montura -> montar -> ruta nada mas cargar
            fase(f"Entrando con {alt}")
            desde = cw._tam()
            cmd("entrar", nombre=alt, preparar="1")
            e = esperar("preparado", desde, 120)
            if e is None or not e["datos"].get("ok"):
                raise Fallo("preparacion: " + (json.dumps(e["datos"]) if e else "sin noticias"))
            log(f"  preparado en {e['datos'].get('segundos')} s desde 'entrar'")
            marca("en_mundo")
            fase("Cabalgando al Guild Merchant")

    junto_al_merchant = WIFI  # en Wifi no hace falta ir al merchant
    if continuar and not WIFI:
        with open(os.path.join(AQUI, "ruta.json"), encoding="utf-8") as f:
            fin_ruta = json.load(f)["puntos"][-1]
        d = ((est["x"] - fin_ruta["x"]) ** 2 + (est["y"] - fin_ruta["y"]) ** 2) ** 0.5
        junto_al_merchant = d < 6
        if junto_al_merchant:
            log("  el alt ya esta junto al merchant: sin ruta")

    if continuar and not junto_al_merchant:
        # montura y ruta paso a paso (alt que ya estaba en el mundo)
        fase("Montando")
        cmd("equipar_montura", timeout=30)
        time.sleep(1.5)
        for i in range(3):
            ok, _ = cmd("montar", timeout=20, obligatorio=(i == 2))
            if ok:
                break
            time.sleep(2)
        time.sleep(1)
        fase("Cabalgando al Guild Merchant")
        desde = cw._tam()
        cmd("ruta")

    if not junto_al_merchant:
        e = esperar(["ruta_fin", "ruta_parada"], desde, 150)
        if e is None or e["tipo"] != "ruta_fin":
            raise Fallo("ruta: " + (json.dumps(e["datos"]) if e else "sin noticias"))
        log("  ruta terminada")
        marca("ruta")

    # alijo
    if WIFI:
        fase("Sacando el cache (Wifi)")
        sacar_wifi()
        marca("sacar")
    else:
        fase("Abriendo el banco")
        abrir_banco()
        ALIJO_FUERA = True
        estado(alijoFuera=True)
        marca("banco")
        cmd("sacar_alijo")  # responde cuando el servidor confirma el traslado
    time.sleep(0.2)
    fase("Abriendo el alijo")
    desde = cw._tam()
    cmd("abrir_alijo")
    e = esperar("propuesta", desde, 20)
    if e is None:
        raise Fallo("no ha llegado la propuesta del alijo")
    prop = e["datos"]
    marca("propuesta")
    # El objetivo se decide aqui con objetivos.json leido en cada intento: asi se pueden
    # cambiar los objetivos desde el panel sin reiniciar nada.
    obj = leer_objetivos()
    for it in prop.get("items", []):
        ev = evaluar(it, obj)
        it["objetivo"] = ev == "objetivo"
        it["cerca"] = ev == "cerca"
        an = anomalia(it, EXTRA.get("alijo", ""))
        if an:
            # no para el bucle: solo deja constancia para que la app avise
            it["anomalia"] = an
            log("  *** FUERA DE REGLAS *** " + it.get("nombre", "") + ": " + an)
            with open(ANOMALIAS, "a", encoding="utf-8") as f:
                f.write(json.dumps({"ts": time.strftime("%Y-%m-%d %H:%M:%S"), "alt": alt, "alijo": EXTRA.get("alijo", ""),
                                    "item": it, "motivo": an}, ensure_ascii=False) + "\n")
    prop["hayObjetivo"] = any(it["objetivo"] for it in prop.get("items", []))
    for it in prop.get("items", []):
        log("  -> {}  rareza={}  prismatic={}  bonus={}  objetivo={}".format(it.get("nombre"), it.get("rareza", "?"), it.get("prismatic"), it.get("bonus"), it["objetivo"]))
    registro = {"ts": time.strftime("%Y-%m-%d %H:%M:%S"), "alt": alt, "items": prop.get("items", []),
                "hayObjetivo": prop.get("hayObjetivo"), "alijo": EXTRA.get("alijo", ""),
                "sesion": ESTADO_ACTUAL.get("sesion"), "dur": round(time.time() - t_intento, 1), "fases": dict(FASES)}
    with open(REGISTRO, "a", encoding="utf-8") as f:
        f.write(json.dumps(registro, ensure_ascii=False) + "\n")
    estado(ultimo=registro)
    if prop.get("hayObjetivo"):
        return "objetivo", prop

    fase("Devolviendo el alijo")
    # la ventana de eleccion puede tardar un instante en existir tras la propuesta
    for i in range(15):
        ok, _ = cmd("cerrar_propuesta", obligatorio=(i == 14), callar_fallo=(i < 14))
        if ok:
            break
        time.sleep(0.2)
    time.sleep(0.3)
    if WIFI:
        devolver_wifi()
    else:
        abrir_banco()
        cmd("devolver_alijo")  # responde cuando el servidor confirma el traslado
    ALIJO_FUERA = False
    estado(alijoFuera=False)
    time.sleep(0.3)

    # salir
    fase("Saliendo a la selección")
    desde = cw._tam()
    cmd("salir")
    if not esperar("personajes", desde, 60):
        raise Fallo("no he vuelto a la seleccion de personaje")
    marca("fuera")
    log("  tiempos: " + "  ".join(f"{k} {v}s" for k, v in FASES.items()))
    time.sleep(ESPERA_MENU)
    return "nada", prop


SONIDO = os.path.join(AQUI, "sonido.json")  # {"archivo": "sonido_exito.mp3" | "", "nombre", "volumen": 0-1} (lo escribe la app)


def pitidos_wav(volumen):
    """WAV en memoria: 5 pitidos de 1200 Hz (300 ms, 150 ms de pausa) con el volumen pedido."""
    import io
    import math
    import struct
    import wave
    hz, tasa = 1200, 44100
    amp = int(32767 * 0.6 * max(0.0, min(1.0, volumen)))
    muestras = bytearray()
    for i in range(5):
        n = int(tasa * 0.3)
        for k in range(n):
            env = min(1.0, k / 220, (n - k) / 220)  # sin chasquidos al empezar/acabar
            muestras += struct.pack("<h", int(amp * env * math.sin(2 * math.pi * hz * k / tasa)))
        if i < 4:
            muestras += b"\0\0" * int(tasa * 0.15)
    buf = io.BytesIO()
    with wave.open(buf, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(tasa)
        w.writeframes(bytes(muestras))
    return buf.getvalue()


def reproducir_archivo(ruta, volumen, max_s=30):
    """Reproduce un audio (mp3, wav, wma, m4a...) con MCI de Windows. Devuelve False si no se pudo."""
    import ctypes
    mci = ctypes.windll.winmm.mciSendStringW
    buf = ctypes.create_unicode_buffer(64)
    alias = "exito_bot"
    mci(f"close {alias}", None, 0, None)
    if mci(f'open "{ruta}" type mpegvideo alias {alias}', None, 0, None) != 0:
        return False
    try:
        mci(f"setaudio {alias} volume to {int(1000 * max(0.0, min(1.0, volumen)))}", None, 0, None)
        if mci(f"play {alias}", None, 0, None) != 0:
            return False
        fin = time.time() + max_s
        while time.time() < fin:
            time.sleep(0.2)
            mci(f"status {alias} mode", buf, 64, None)
            if buf.value != "playing":
                break
        return True
    finally:
        mci(f"close {alias}", None, 0, None)


def alarma():
    cfg = {}
    try:
        with open(SONIDO, encoding="utf-8") as f:
            cfg = json.load(f)
    except Exception:
        pass
    try:
        volumen = float(cfg.get("volumen", 1.0))
    except Exception:
        volumen = 1.0
    if volumen <= 0:
        return
    archivo = cfg.get("archivo") or ""
    if archivo:
        ruta = archivo if os.path.isabs(archivo) else os.path.join(AQUI, archivo)
        try:
            if os.path.isfile(ruta) and reproducir_archivo(ruta, volumen):
                return
            log(f"No se pudo reproducir el sonido elegido ({archivo}): suena el pitido")
        except Exception as e:
            log(f"No se pudo reproducir el sonido elegido ({e}): suena el pitido")
    try:
        import winsound
        winsound.PlaySound(pitidos_wav(volumen), winsound.SND_MEMORY)
    except Exception:
        pass


def borrar():
    ir_a_seleccion()
    fase("Borrando alts")
    antes = personajes()
    log("Personajes: " + ", ".join(f"{p['nombre']}(niv {p['nivel']})" for p in antes))
    # El mod borra de forma fiable un alt por orden: se repite hasta que no quede ninguno.
    t0 = time.time()
    for _ in range(4):
        quedan = [p for p in personajes() if p["nombre"] in ALTS and p["nivel"] <= 5]
        if not quedan:
            break
        ok, det = cmd("borrar_alts", timeout=90, obligatorio=False)
        if not ok and "rechazado" in det:
            raise FalloGrave("el servidor ha rechazado el borrado; espera unos minutos antes de seguir")
        time.sleep(0.5)
    log(f"  borrado en {time.time() - t0:.1f} s")
    despues = personajes()
    log("Quedan: " + ", ".join(f"{p['nombre']}(niv {p['nivel']})" for p in despues))
    if any(p["nombre"] in ALTS and p["nivel"] <= 5 for p in despues):
        raise FalloGrave("no he podido borrar todos los alts")
    return 0


def valor(args, nombre, defecto):
    if nombre in args:
        return int(args[args.index(nombre) + 1])
    return defecto


def terminar(codigo, motivo):
    estado(activo=False, fase=motivo, faseDesde=time.time(), salida=codigo, fin=time.time())
    return codigo


def sincronizar_ruta():
    """El mod lee la ruta de su carpeta de config: se copia bot/ruta.json si falta o es distinta."""
    origen, destino = os.path.join(AQUI, "ruta.json"), os.path.join(cw.DIR, "ruta.json")
    try:
        with open(origen, "rb") as f:
            datos = f.read()
        try:
            with open(destino, "rb") as f:
                if f.read() == datos:
                    return
        except OSError:
            pass
        os.makedirs(cw.DIR, exist_ok=True)
        with open(destino, "wb") as f:
            f.write(datos)
        log("Ruta copiada a la carpeta del mod")
    except OSError as e:
        log("AVISO: no he podido copiar la ruta al mod: " + str(e))


def main():
    global ROTAR, ALIJO_FUERA, WIFI
    args = sys.argv[1:]
    estado(activo=True, pid=os.getpid(), inicio=time.time(), sesion=time.strftime("%Y%m%d-%H%M%S"),
           intento=0, alt=None, alijoFuera=False, objetivo=None, ultimo=None, error=None, salida=None, fin=None, reintentosHechos=0)
    if "--borrar" in args:
        try:
            return terminar(borrar(), "Alts borrados")
        except Fallo as e:
            log("ERROR: " + str(e))
            estado(error=str(e))
            return terminar(1, "Error")
    if os.path.exists(BLOQUEO):
        msg = ("un intento anterior fallo con el alijo fuera del stash: comprueba en el juego que el "
               "alijo esta en el stash y desbloquea desde el panel (o borra bot/ALIJO_FUERA)")
        log("ERROR: " + msg)
        estado(error=msg)
        return terminar(1, "Bloqueado")
    sincronizar_ruta()
    maximo = valor(args, "--max", 1)
    max_min = valor(args, "--max-min", 0)
    reintentos = valor(args, "--reintentos", 0)
    ROTAR = "--auto-borrar" in args
    WIFI = "--wifi" in args
    if WIFI:
        log("Modo Wifi: stash a distancia, sin ruta")
    estado(maximo=maximo, maxMin=max_min, reintentos=reintentos, wifi=WIFI)
    inicio = time.time()
    n = 0
    seguidos = 0
    continuar = "--continuar" in args
    while maximo == 0 or n < maximo:
        if os.path.exists(PARAR):
            log("Encontrado bot/PARAR: me detengo")
            return terminar(0, "Parado")
        if max_min and time.time() - inicio >= max_min * 60:
            log(f"Limite de {max_min} min alcanzado: me detengo")
            return terminar(0, "Límite de tiempo")
        n += 1
        try:
            res, prop = intento(n, continuar=continuar)
            continuar = False
            seguidos = 0
            if res == "borrar" and ROTAR:
                log("Los 4 alts existen: borrado automatico")
                borrar()
                res, prop = intento(n)
        except Fallo as e:
            log("ERROR: " + str(e))
            estado(error=str(e))
            continuar = False
            grave = isinstance(e, FalloGrave) or ALIJO_FUERA
            if grave or seguidos >= reintentos:
                if ALIJO_FUERA:
                    log("El alijo puede estar fuera del stash: no reintento (revisalo en el juego)")
                    estado(error=str(e) + " (el alijo puede estar fuera del stash)")
                    with open(BLOQUEO, "w", encoding="utf-8") as f:
                        f.write(json.dumps({"ts": time.time(), "alt": ESTADO_ACTUAL.get("alt"), "error": str(e)}))
                return terminar(1, "Error")
            seguidos += 1
            estado(reintentosHechos=ESTADO_ACTUAL.get("reintentosHechos", 0) + 1)
            log(f"Fallo antes de sacar el alijo: reintento ({seguidos}/{reintentos}) en 5 s")
            fase(f"Reintentando ({seguidos}/{reintentos})")
            time.sleep(5)
            continue
        if res == "borrar":
            log("Los 4 alts ya existen: hace falta borrarlos (confirmacion del usuario)")
            return terminar(20, "Faltan huecos de alt")
        if res == "objetivo":
            log("*** HAY OBJETIVO *** La ventana queda abierta: elige la pieza tu.")
            estado(objetivo=prop)
            terminar(10, "¡Objetivo encontrado!")
            alarma()
            return 10
    log("Intentos terminados sin objetivo")
    return terminar(0, "Intentos terminados")


if __name__ == "__main__":
    sys.exit(main())
