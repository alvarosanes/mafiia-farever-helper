package modutils;

import haxe.Json;
import hlx.runtime.HlxPrefixControl;
import hlx.runtime.ModConfig;
import hlx.runtime.ResolvedMember;
import sys.FileSystem;
import sys.io.File;

typedef ModUtilsConfig = {
    var enabled:Bool;
    /** Ids de las piezas buscadas, separados por comas. Vacio = cualquier pieza. */
    var objetivos:String;
    /** Exigir el flag Prismatic. */
    var requierePrismatic:Bool;
    /** Bonus de infusion exigido (CritChanceRating, FervorRating, ArmorPenetrationRating,
        SpellPenetrationRating). Vacio = cualquiera. */
    var bonus:String;
    /** Cerrar solo el cartel de lore/intro (ui.win.FareverIntro) al aparecer. */
    var cerrarLore:Bool;
    /** Nombres de los alts, en orden. Son los UNICOS que se pueden crear, usar o borrar. */
    var nombresAlts:String;
    /** Nivel maximo de un personaje para poder borrarlo. Protege al main. */
    var nivelMaxBorrar:Int;
    /** Id del objeto alijo a mover/abrir. */
    var alijo:String;
    /** Id de la montura a equipar. Vacio = la primera de la coleccion. */
    var montura:String;
    /** Id de la clase al crear el personaje. */
    var clase:String;
}

/**
 * Observa el juego y ejecuta comandos que el bot escribe en
 * hlx/config/mod-utils/comando.json  ->  {"id": 7, "accion": "sacar_alijo", ...}
 *
 * Salida en hlx/config/mod-utils/:
 *   estado.json    ultimo evento
 *   eventos.jsonl  historial
 *   pos.json       posicion del heroe (cada 0,15 s en el mundo)
 *
 * Seguridad: las acciones dentro del mundo solo se hacen si el heroe es un alt
 * (nombre en nombresAlts). Borrar exige nombre en la lista Y nivel <= nivelMaxBorrar.
 */
@:build(hlx.runtime.Mod.build())
class ModUtilsMod {
    @:hlx.config
    static var config:ModUtilsConfig = {
        enabled: true,
        // Lista del usuario (2026-12-06). Hands/Feet probablemente nunca llevan bonus Crit.
        objetivos: "Head_EManfish_Wiz,Shoulders_EKobold_Wiz,Hands_ECrimson_Wiz,Feet_ECrimson_Wiz",
        requierePrismatic: true,
        bonus: "CritChanceRating",
        cerrarLore: true,
        nombresAlts: "111,222,333,444",
        nivelMaxBorrar: 5,
        alijo: "HM_Gear_Cache_35",
        montura: "",
        clase: "Mage"
    };

    // Indices de st.ItemFlag: Flawless = 0, Prismatic = 1
    static inline var FLAG_FLAWLESS = 1 << 0;
    static inline var FLAG_PRISMATIC = 1 << 1;

    static inline var DIR = "hlx/config/mod-utils";
    static var seq:Int = 0;
    static var escena:String = "desconocida";
    static var ultimasPropuestas:Array<Dynamic> = [];
    static var members:Map<String, ResolvedMember> = [];

    // Referencias vivas del juego
    static var gameApp:Dynamic = null;
    static var pantallaSeleccion:Dynamic = null;
    static var pantallaCreacion:Dynamic = null;
    static var ventanaBanco:Dynamic = null;
    static var dialogoActual:Dynamic = null;
    static var errorPendiente:Dynamic = null;
    static var gainItemActual:Dynamic = null;
    static var personajes:Array<Dynamic> = [];

    // Cartel de lore
    static var lorePendiente:Dynamic = null;
    static var loreFrames:Int = 0;

    // Comandos
    static var frame:Int = 0;
    static var ultimoComando:Int = -1;
    static var crearPendiente:String = null;
    static var crearCmd:Int = -1;
    static var crearEn:Float = 0;              // momento de rellenar la pantalla de creacion
    static var proximoComando:Float = 0;
    static var proximaPosicion:Float = 0;
    static var borrando:Bool = false;
    static var borrarCmd:Int = -1;
    static var borradosPedidos:Array<String> = [];
    static var borrarSolo:String = null;
    static var borrarSiguienteEn:Float = -1;  // momento de pedir el siguiente borrado
    static var borrarLimite:Float = 0;         // limite para que llegue la lista tras pedir uno
    static var borrarReintentos:Int = 0;

    static function main():Void {
        config = ModConfig.load(HlxRuntime.moduleName(), config);
        config.save();
        try if (!FileSystem.exists(DIR)) FileSystem.createDirectory(DIR) catch (_:Dynamic) {}
        // No ejecutar un comando viejo que quedara en el archivo
        var c = leerComando();
        if (c != null) ultimoComando = entero(campo(c, "id"), -1);
        emitir("inicio", {});
    }

    // =====================================================================
    // Pantallas
    // =====================================================================

    @:hlx.postfix(ui.win.CharacterSelectScreen.init)
    static function enSeleccion(instance:Dynamic, result:Void):Void {
        pantallaSeleccion = instance;
        pantallaCreacion = null;
        gameApp = null;
        ventanaBanco = null;
        dialogoActual = null;
        cambiarEscena("seleccion_personaje");
    }

    @:hlx.postfix(ui.win.CharacterSelectScreen.setCharacterList)
    static function alRecibirPersonajes(instance:Dynamic, list:Dynamic, result:Void):Void {
        pantallaSeleccion = instance;
        try {
            personajes = arrayDe(list);
            var resumen = [for (p in personajes) resumenPersonaje(p)];
            emitir("personajes", {lista: resumen});
            // La pantalla se reconstruye al llegar la lista: el siguiente borrado se pide
            // un instante despues (pedirlo aqui mismo se pierde).
            if (borrando) borrarSiguienteEn = ahora() + 0.4;
        } catch (e:Dynamic) emitir("error", {donde: "personajes", detalle: Std.string(e)});
    }

    @:hlx.postfix(ui.win.CharacterCreationScreen.init)
    static function enCreacion(instance:Dynamic, result:Void):Void {
        pantallaCreacion = instance;
        crearEn = ahora() + CREAR_ESPERA;
        cambiarEscena("creacion_personaje");
    }

    @:hlx.postfix(GameApp.init)
    static function enJuego(instance:Dynamic, result:Void):Void {
        gameApp = instance;
        pantallaSeleccion = null;
        pantallaCreacion = null;
        cambiarEscena("en_juego");
        emitir("heroe", {nombre: nombreHeroe(), esAlt: heroeEsAlt()});
    }

    @:hlx.postfix(ui.win.BankWindow.init)
    static function enBanco(instance:Dynamic, result:Void):Void {
        ventanaBanco = instance;
        emitir("stash_abierto", {});
    }

    // BankWindow extiende InventoryWindow: su init tambien pasa por aqui. Se filtra.
    @:hlx.postfix(ui.win.InventoryWindow.init)
    static function enInventario(instance:Dynamic, result:Void):Void {
        if (esTipo(instance, "ui.win.BankWindow")) return;
        emitir("inventario_abierto", {});
    }

    // Toda ventana pasa por BaseWindow.init (super). Se registra su tipo.
    @:hlx.postfix(ui.win.BaseWindow.init)
    static function alAbrirVentana(instance:Dynamic, result:Void):Void {
        var tipo = tipoDe(instance);
        emitir("ventana", {tipo: tipo});
        if (tipo == "ui.win.DialogBar") dialogoActual = instance;
        // Ventana de error mientras se borra = el servidor ha rechazado el borrado: se cierra
        // y se para (sin reintentar, para no insistir al servidor).
        if (borrando && tipo == "ui.win.BaseDialog") {
            borrando = false;
            borrarSiguienteEn = -1;
            errorPendiente = instance;
            resultado(borrarCmd, "borrar_alts", false, "el servidor ha rechazado el borrado");
        }
        if (config.cerrarLore && tipo == "ui.win.FareverIntro") {
            lorePendiente = instance;
            loreFrames = 2;   // se cierra en cuanto termina de construirse
            loreVisto = true;
        }
    }

    @:hlx.postfix(ui.win.BaseWindow.onRemove)
    static function alQuitarVentana(instance:Dynamic, result:Void):Void {
        if (instance == dialogoActual) dialogoActual = null;
        if (instance == ventanaBanco) {
            ventanaBanco = null;
            emitir("stash_cerrado", {});
        }
    }

    // =====================================================================
    // Bucle de frames (mundo y menu)
    // =====================================================================

    @:hlx.prefix(GameApp.update)
    static function frameJuego(instance:Dynamic, dt:Float):HlxPrefixControl {
        gameApp = instance;
        tick(true);
        return Continue;
    }

    @:hlx.prefix(MenuApp.update)
    static function frameMenu(instance:Dynamic, dt:Float):HlxPrefixControl {
        tick(false);
        return Continue;
    }

    static function tick(enMundo:Bool):Void {
        frame++;
        try {
            if (errorPendiente != null) {
                var w = errorPendiente;
                errorPendiente = null;
                try llamar("ui.win.BaseWindow", "closeWindow", [w, null]) catch (_:Dynamic) {}
            }
            if (lorePendiente != null && --loreFrames <= 0) {
                var w = lorePendiente;
                lorePendiente = null;
                llamar("ui.win.TitleWindow", "closeWindow", [w, null]);
                emitir("lore_cerrado", {});
            }
            if (crearPendiente != null && pantallaCreacion != null && ahora() >= crearEn) completarCreacion();
            if (borrando) vigilarBorrado();
            if (ruta != null) vigilarRuta();
            if (montarCmd >= 0) vigilarMontar();
            if (enMundo && prep != PREP_NADA) vigilarPreparacion();
            // Por tiempo real, no por frames: igual a 30 que a 240 FPS
            var t = ahora();
            if (enMundo && t >= proximaPosicion) { proximaPosicion = t + 0.15; escribirPosicion(); }
            if (t >= proximoComando) { proximoComando = t + 0.1; revisarComando(); }
        } catch (e:Dynamic) emitir("error", {donde: "tick", detalle: Std.string(e)});
    }

    // =====================================================================
    // Comandos
    // =====================================================================

    static function leerComando():Dynamic {
        try {
            var p = DIR + "/comando.json";
            if (!FileSystem.exists(p)) return null;
            return Json.parse(File.getContent(p));
        } catch (_:Dynamic) return null;
    }

    static function revisarComando():Void {
        var c = leerComando();
        if (c == null) return;
        var id = entero(campo(c, "id"), -1);
        if (id < 0 || id == ultimoComando) return;
        ultimoComando = id;
        var accion = texto(campo(c, "accion"));
        emitir("comando", {id: id, accion: accion});
        try ejecutar(id, accion, c) catch (e:Dynamic) resultado(id, accion, false, Std.string(e));
    }

    static function ejecutar(id:Int, accion:String, c:Dynamic):Void {
        // 0.18: cualquier comando puede cambiar alijo/clase sin reiniciar el juego
        var a = texto(campo(c, "alijo"));
        if (a != null && a != "") config.alijo = a;
        var k = texto(campo(c, "clase"));
        if (k != null && k != "") config.clase = k;
        switch accion {
            case "ping": resultado(id, accion, true, escena);
            case "personajes": resultado(id, accion, true, Json.stringify([for (p in personajes) resumenPersonaje(p)]));
            case "crear_alt": cmdCrearAlt(id, texto(campo(c, "nombre")));
            case "entrar": cmdEntrar(id, texto(campo(c, "nombre")), texto(campo(c, "preparar")) == "1");
            case "borrar_alts": cmdBorrarAlts(id, null);
            case "borrar_alt": cmdBorrarAlts(id, texto(campo(c, "heroID")));
            case "salir": cmdSalir(id);
            case "equipar_montura": cmdEquiparMontura(id);
            case "sacar_alijo": cmdMoverAlijo(id, true, texto(campo(c, "remoto")) == "1");
            case "devolver_alijo": cmdMoverAlijo(id, false, texto(campo(c, "remoto")) == "1");
            case "bancos": cmdBancos(id);
            case "abrir_alijo": cmdAbrirAlijo(id);
            case "cerrar_propuesta": cmdCerrarPropuesta(id);
            case "estado_heroe": resultado(id, accion, true, Json.stringify(estadoHeroe()));
            case "ruta": cmdRuta(id, texto(campo(c, "archivo")));
            case "parar_ruta": pararRuta("parada"); resultado(id, accion, true, "");
            case "interactuar": cmdInteractuar(id);
            case "elegir_dialogo": cmdElegirDialogo(id, texto(campo(c, "opcion")));
            case "montar": cmdMontar(id);
            default: resultado(id, accion, false, "accion desconocida");
        }
    }

    static function resultado(id:Int, accion:String, ok:Bool, detalle:String):Void
        emitir("resultado", {id: id, accion: accion, ok: ok, detalle: detalle});

    // ---------- Personajes ----------

    static function cmdCrearAlt(id:Int, pedido:String):Void {
        if (pantallaSeleccion == null) return resultado(id, "crear_alt", false, "no estoy en seleccion de personaje");
        var usados = [for (p in personajes) nombreDePersonaje(p)];
        var libre:String = null;
        if (pedido != null && pedido != "") {
            if (lista(config.nombresAlts).indexOf(pedido) < 0) return resultado(id, "crear_alt", false, "nombre no permitido: " + pedido);
            if (usados.indexOf(pedido) >= 0) return resultado(id, "crear_alt", false, "ya existe " + pedido);
            libre = pedido;
        } else
            for (n in lista(config.nombresAlts)) if (usados.indexOf(n) < 0) { libre = n; break; }
        if (libre == null) return resultado(id, "crear_alt", false, "sin_hueco");
        crearPendiente = libre;
        crearCmd = id;
        crearEn = ahora() + CREAR_ESPERA;
        llamar("ui.win.CharacterSelectScreen", "onCreateCharacterPressed", [pantallaSeleccion]);
        emitir("creando", {nombre: libre});
    }

    static function completarCreacion():Void {
        var nombre = crearPendiente;
        crearPendiente = null;
        var s = pantallaCreacion;
        try {
            HlxRuntime.setField(s, "currentClass", strJuego(config.clase));
            var input = campo(campo(s, "characterName"), "input");
            if (miembro("ui.comp.FmtTextInput", "set_text") != null)
                llamar("ui.comp.FmtTextInput", "set_text", [input, strJuego(nombre)]);
            else
                HlxRuntime.setField(input, "text", strJuego(nombre));
            llamar("ui.win.CharacterCreationScreen", "createCharacter", [s]);
            resultado(crearCmd, "crear_alt", true, nombre);
        } catch (e:Dynamic) resultado(crearCmd, "crear_alt", false, Std.string(e));
    }

    static function cmdEntrar(id:Int, nombre:String, preparar:Bool):Void {
        if (pantallaSeleccion == null) return resultado(id, "entrar", false, "no estoy en seleccion de personaje");
        if (lista(config.nombresAlts).indexOf(nombre) < 0) return resultado(id, "entrar", false, "solo se entra con alts");
        for (p in personajes) if (nombreDePersonaje(p) == nombre) {
            loreVisto = false;
            if (preparar) {
                prepInicio = ahora();
                fasePrep(PREP_CARGA);
            }
            llamar("ui.win.CharacterSelectScreen", "setCurrentCharacter", [pantallaSeleccion, p]);
            llamar("ui.win.CharacterSelectScreen", "onCharacterSelected", [pantallaSeleccion]);
            return resultado(id, "entrar", true, nombre);
        }
        resultado(id, "entrar", false, "no existe " + nombre);
    }

    /** soloHeroID == null: todos los alts validos. Si no, solo ese (si pasa los mismos filtros). */
    static function cmdBorrarAlts(id:Int, soloHeroID:String):Void {
        if (pantallaSeleccion == null) return resultado(id, "borrar_alts", false, "no estoy en seleccion de personaje");
        borrarSolo = (soloHeroID == null || soloHeroID == "") ? null : soloHeroID;
        borrando = true;
        borrarCmd = id;
        borradosPedidos = [];
        borrarReintentos = 0;
        borrarSiguienteEn = -1;
        siguienteBorrado();
    }

    /** RequestHandler.sendRequest descarta en silencio una peticion repetida antes de
        REQUEST_COOLDOWN segundos, y el servidor rechaza los borrados demasiado seguidos.
        Se respeta esa espera (leida del juego) entre un borrado y el siguiente. */
    static var cooldownPeticion:Float = -1;
    static var ultimoBorradoPedido:Float = -1e9;
    static function esperaEntreBorrados():Float {
        if (cooldownPeticion < 0) {
            cooldownPeticion = 5;
            try {
                var t = HlxRuntime.resolveType("RequestHandler");
                var v:Dynamic = t == null ? null : HlxRuntime.resolveStaticField(t, "REQUEST_COOLDOWN");
                if (v != null && numero(v) > 0) cooldownPeticion = numero(v);
            } catch (_:Dynamic) {}
            emitir("espera_peticiones", {segundos: cooldownPeticion});
        }
        return cooldownPeticion + 0.3;
    }

    static function vigilarBorrado():Void {
        var t = ahora();
        if (borrarSiguienteEn > 0) {
            if (t >= borrarSiguienteEn && pantallaSeleccion != null) {
                borrarSiguienteEn = -1;
                siguienteBorrado();
            }
            return;
        }
        if (t > borrarLimite) {
            // la lista no se ha refrescado: se reintenta el ultimo (sigue pasando los filtros)
            if (borrarReintentos++ < 1 && borradosPedidos.length > 0) {
                emitir("borrado_reintento", {heroID: borradosPedidos.pop()});
                siguienteBorrado();
            } else {
                borrando = false;
                resultado(borrarCmd, "borrar_alts", false, "timeout esperando la lista de personajes");
            }
        }
    }

    /** Borra UN alt valido; el siguiente se borra cuando llega la lista actualizada. */
    static function siguienteBorrado():Void {
        var alts = lista(config.nombresAlts);
        var espera = esperaEntreBorrados();
        for (p in personajes) {
            var nombre = nombreDePersonaje(p);
            var nivel = entero(campo(campo(p, "header"), "level"), 9999);
            var heroId = texto(campo(p, "heroID"));
            if (alts.indexOf(nombre) < 0) continue;              // no es un alt
            if (nivel > config.nivelMaxBorrar) {                 // demasiado nivel: nunca
                emitir("borrado_rechazado", {nombre: nombre, nivel: nivel});
                continue;
            }
            if (borradosPedidos.indexOf(heroId) >= 0) continue;  // ya pedido
            if (borrarSolo != null && heroId != borrarSolo) continue;
            var listo = ultimoBorradoPedido + espera;
            if (ahora() < listo) {                               // respeta la espera del juego
                borrarSiguienteEn = listo;
                return;
            }
            borradosPedidos.push(heroId);
            emitir("borrando", {nombre: nombre, nivel: nivel, heroID: heroId,
                clase: texto(campo(campo(p, "header"), "kind"))});
            llamar("ui.win.CharacterSelectScreen", "requestCharacterDeletion", [pantallaSeleccion, p]);
            ultimoBorradoPedido = ahora();
            borrarLimite = ultimoBorradoPedido + espera + 3;
            return;
        }
        borrando = false;
        resultado(borrarCmd, "borrar_alts", true, "borrados: " + borradosPedidos.length);
    }

    static function cmdSalir(id:Int):Void {
        if (gameApp == null) return resultado(id, "salir", false, "no estoy en el mundo");
        llamar("GameApp", "leaveGame", [gameApp, null]);
        resultado(id, "salir", true, "");
    }

    // ---------- En el mundo (solo alts) ----------

    static function exigirAlt(id:Int, accion:String):Bool {
        if (gameApp == null) { resultado(id, accion, false, "no estoy en el mundo"); return false; }
        if (!heroeEsAlt()) { resultado(id, accion, false, "el heroe no es un alt: " + nombreHeroe()); return false; }
        return true;
    }

    static function cmdEquiparMontura(id:Int):Void {
        if (!exigirAlt(id, "equipar_montura")) return;
        equiparMontura(function(ok:Bool, detalle:String) resultado(id, "equipar_montura", ok, detalle));
    }

    /** Equipa la montura configurada (o la primera). fin(ok, detalle) se llama una vez. */
    static function equiparMontura(fin:(Bool, String) -> Void):Void {
        var player = campo(gameApp, "me");
        var coleccion = llamar("st.Player", "get_collection", [player]);
        var ids:Array<String> = [];
        for (m in arrayDe(campo(campo(coleccion, "mounts"), "array"))) {
            var mid = texto(campo(m, "kind"));
            if (mid == "") mid = texto(campo(m, "id"));
            if (mid == "") mid = texto(m);
            if (mid != "") ids.push(mid);
        }
        var elegida = StringTools.trim(config.montura);
        if (elegida == "" || ids.indexOf(elegida) < 0) elegida = ids.length > 0 ? ids[0] : "";
        if (elegida == "") return fin(false, "no hay monturas en la coleccion");
        var cb = function(ok:Bool):Void fin(ok, elegida);
        var razon = llamar("st.player.Collection", "equipItem", [coleccion, strJuego(elegida), cb]);
        if (rechazado(razon)) fin(false, "rechazado: " + texto(razon));
    }

    // ---------- Stash remoto (0.21, experimental) ----------
    // El stash es hero.loadout.banks[i] (es lo unico que lee BankWindow.getInventory).
    // El codigo de servidor que viene en el juego (Inventory.checkTransfer) solo valida
    // propiedad y hueco, no distancia al banco. Con remoto=1 se pide el traspaso sin
    // abrir el banco. Prueba unica: si el servidor rechaza, no se repite.

    static var bancoRemoto:Int = -1;

    static function bancosDelHeroe():Array<Dynamic> {
        var hero = campo(gameApp, "hero");
        var banks = campo(campo(hero, "loadout"), "banks");
        return arrayDe(campo(banks, "array"));
    }

    static function cmdBancos(id:Int):Void {
        if (!exigirAlt(id, "bancos")) return;
        var info:Array<Dynamic> = [];
        var i = 0;
        for (b in bancosDelHeroe()) {
            var items:Array<String> = [];
            if (b != null) {
                var n = entero(llamar("st.Inventory", "getTotalSlots", [b]), 0);
                for (s in 0...n) {
                    var it = llamar("st.Inventory", "getItem", [b, s]);
                    if (it != null) items.push(texto(campo(it, "kind")));
                }
            }
            info.push({indice: i, nulo: b == null, slots: b == null ? 0 : entero(llamar("st.Inventory", "getTotalSlots", [b]), 0),
                items: items, alijo: b == null ? -1 : buscarItem(b, config.alijo)});
            i++;
        }
        emitir("bancos", {lista: info});
        resultado(id, "bancos", true, Json.stringify(info));
    }

    static function bancoRemotoCon(sacar:Bool):{banco:Dynamic, indice:Int} {
        var bancos = bancosDelHeroe();
        if (sacar) {
            for (i in 0...bancos.length) if (bancos[i] != null && buscarItem(bancos[i], config.alijo) >= 0) return {banco: bancos[i], indice: i};
            return null;
        }
        if (bancoRemoto >= 0 && bancoRemoto < bancos.length && bancos[bancoRemoto] != null) return {banco: bancos[bancoRemoto], indice: bancoRemoto};
        return null;
    }

    static function cmdMoverAlijo(id:Int, sacar:Bool, remoto:Bool = false):Void {
        var accion = sacar ? "sacar_alijo" : "devolver_alijo";
        if (!exigirAlt(id, accion)) return;
        var banco:Dynamic = null;
        if (remoto) {
            var r = bancoRemotoCon(sacar);
            if (r == null) return resultado(id, accion, false, sacar ? "remoto: ningun banco del heroe contiene " + config.alijo + " (stash no cargado?)" : "remoto: no se de que banco salio el alijo");
            banco = r.banco;
            if (sacar) bancoRemoto = r.indice;
        } else {
            if (ventanaBanco == null) return resultado(id, accion, false, "el stash no esta abierto");
            banco = llamar("ui.win.BankWindow", "getInventory", [ventanaBanco]);
        }
        var hero = campo(gameApp, "hero");
        var loadout = campo(hero, "loadout");
        var bolsa = campo(loadout, "inventory");
        var origen = sacar ? banco : bolsa;
        var destino = sacar ? bolsa : banco;
        var idx = buscarItem(origen, config.alijo);
        if (idx < 0) return resultado(id, accion, false, "no encuentro " + config.alijo + (sacar ? " en el stash" : " en el inventario"));
        var cb = function(ok:Bool):Void resultado(id, accion, ok, "slot " + idx);
        var razon = llamar("st.Loadout", "requestTransfer", [loadout, origen, idx, destino, cb]);
        if (rechazado(razon)) resultado(id, accion, false, "rechazado: " + texto(razon));
    }

    /** EReason: null u "Ok" = aceptado; cualquier otro valor = motivo del rechazo. */
    static function rechazado(razon:Dynamic):Bool {
        var t = texto(razon);
        return t != "" && t != "Ok";
    }

    static function cmdAbrirAlijo(id:Int):Void {
        if (!exigirAlt(id, "abrir_alijo")) return;
        var hero = campo(gameApp, "hero");
        var bolsa = campo(campo(hero, "loadout"), "inventory");
        var idx = buscarItem(bolsa, config.alijo);
        if (idx < 0) return resultado(id, "abrir_alijo", false, "no encuentro " + config.alijo + " en el inventario");
        var item = llamar("st.Inventory", "getItem", [bolsa, idx]);
        llamar("st.Item", "requestUse", [item, hero]);
        resultado(id, "abrir_alijo", true, "slot " + idx);
    }

    static function cmdCerrarPropuesta(id:Int):Void {
        var pick = campo(gainItemActual, "pick");
        if (pick == null) return resultado(id, "cerrar_propuesta", false, "no hay ventana de eleccion");
        llamar("ui.win.PickItem", "closeWindow", [pick, null]);
        gainItemActual = null;
        resultado(id, "cerrar_propuesta", true, "");
    }

    // ---------- Piloto automatico ----------
    // El juego calcula cada frame la direccion de movimiento (en coordenadas del mundo)
    // y la aplica con UnitController.setMoveDirection. Mientras hay ruta activa se
    // sustituye esa direccion por la que lleva al siguiente punto.

    static var ruta:Array<{x:Float, y:Float}> = null;
    static var rutaIdx:Int = 0;
    static var rutaInicio:Float = 0;
    static var rutaRevision:Float = 0;
    static var rutaMejor:Float = 1e9;
    static var rutaUltX:Float = 0;
    static var rutaUltY:Float = 0;
    static var rutaQuieto:Int = 0;
    static var playerController:Dynamic = null;

    static inline var RUTA_ALCANCE = 4.0;     // distancia para pasar al siguiente punto
    static inline var RUTA_LLEGADA = 1.5;     // distancia al punto final para terminar
    static inline var RUTA_INICIO_MAX = 20.0; // el heroe debe empezar cerca del primer punto
    static inline var RUTA_MAX_SEG = 120.0;   // tiempo maximo de una ruta
    static inline var RUTA_REVISION = 1.0;    // cada cuanto se comprueba si esta atascado
    static inline var MONTAR_MAX_SEG = 10.0;
    static inline var CREAR_ESPERA = 0.5;     // margen tras abrir la pantalla de creacion

    // Diagnostico del piloto
    static var diagDirigir:Int = 0;
    static var diagPC:Int = 0;
    static var diagTipos:String = "";

    @:hlx.prefix(client.PlayerController.update)
    static function alActualizarJugador(instance:Dynamic, dt:Float):HlxPrefixControl {
        playerController = instance;
        return Continue;
    }

    /** El controlador del jugador actual (client.PlayerController.inst). */
    static function controladorActual():Dynamic {
        try {
            var t = HlxRuntime.resolveType("client.PlayerController");
            var pc = t == null ? null : HlxRuntime.resolveStaticField(t, "inst");
            if (pc != null) return pc;
        } catch (_:Dynamic) {}
        return playerController;
    }

    // El juego ignora los controles si su ventana no tiene el foco (App.allowInputs).
    // Su propia preferencia DevPrefs.padIgnoreWindowFocus se salta esa comprobacion:
    // se activa solo mientras el bot mueve o monta al personaje y luego se restaura.
    static var focoUsos:Int = 0;
    static var focoOriginal:Dynamic = null;

    static function prefsJuego():Dynamic {
        var t = HlxRuntime.resolveType("Config");
        return t == null ? null : HlxRuntime.resolveStaticField(t, "prefs");
    }

    static function forzarFoco(activar:Bool):Void {
        try {
            var prefs = prefsJuego();
            if (prefs == null) { emitir("error", {donde: "forzarFoco", detalle: "no encuentro Config.prefs"}); return; }
            if (activar) {
                if (focoUsos++ == 0) {
                    focoOriginal = Reflect.field(prefs, "padIgnoreWindowFocus");
                    HlxRuntime.setField(prefs, "padIgnoreWindowFocus", true);
                }
            } else if (focoUsos > 0 && --focoUsos == 0) {
                HlxRuntime.setField(prefs, "padIgnoreWindowFocus", focoOriginal == true);
            }
        } catch (e:Dynamic) emitir("error", {donde: "forzarFoco", detalle: Std.string(e)});
    }

    /** Segunda via: tras actualizar el controlador, fija moveX/moveY en la unidad
        controlada (heroe y, si va montado, la montura). */
    @:hlx.postfix(client.PlayerController.update)
    static function trasActualizarJugador(instance:Dynamic, dt:Float, result:Void):Void {
        if (ruta == null || gameApp == null) return;
        try {
            diagPC++;
            var hero = campo(gameApp, "hero");
            var hx = numero(campo(hero, "posx")), hy = numero(campo(hero, "posy"));
            var d = direccionRuta(hx, hy);
            if (d == null) return;
            var unidades:Array<Dynamic> = [campo(instance, "unit")];
            var ov = campo(instance, "overrideController");
            if (ov != null) unidades.push(campo(ov, "unit"));
            var tipos = [];
            for (u in unidades) if (u != null) {
                llamar("ent.Unit", "set_moveX", [u, d.dx]);
                llamar("ent.Unit", "set_moveY", [u, d.dy]);
                tipos.push(tipoDe(u));
            }
            diagTipos = tipos.join(",");
        } catch (e:Dynamic) {
            emitir("error", {donde: "trasActualizarJugador", detalle: Std.string(e)});
            pararRuta("error");
        }
    }

    /** Direccion unitaria hacia el siguiente punto; null si ha terminado (y para la ruta). */
    static function direccionRuta(hx:Float, hy:Float):{dx:Float, dy:Float} {
        if (ruta == null) return null;
        var ultimo = ruta.length - 1;
        while (rutaIdx < ultimo && dist(ruta[rutaIdx], hx, hy) < RUTA_ALCANCE) rutaIdx++;
        var p = ruta[rutaIdx];
        var d = dist(p, hx, hy);
        if (rutaIdx == ultimo && d < RUTA_LLEGADA) {
            pararRuta("fin");
            return null;
        }
        return {dx: (p.x - hx) / d, dy: (p.y - hy) / d};
    }

    @:hlx.prefix(client.UnitController.setMoveDirection)
    static function dirigir(instance:Dynamic, dir:Dynamic):HlxPrefixControl {
        if (ruta == null || gameApp == null || dir == null) return Continue;
        diagDirigir++;
        try {
            var hero = campo(gameApp, "hero");
            var unit = campo(instance, "unit");
            if (hero == null || unit == null) return Continue;
            var hx = numero(campo(hero, "posx")), hy = numero(campo(hero, "posy"));
            // solo el heroe propio o su montura (misma posicion)
            if (unit != hero) {
                var ux = numero(campo(unit, "posx")), uy = numero(campo(unit, "posy"));
                if (Math.sqrt((ux - hx) * (ux - hx) + (uy - hy) * (uy - hy)) > 5) return Continue;
            }
            var ultimo = ruta.length - 1;
            while (rutaIdx < ultimo && dist(ruta[rutaIdx], hx, hy) < RUTA_ALCANCE) rutaIdx++;
            var p = ruta[rutaIdx];
            var d = dist(p, hx, hy);
            if (rutaIdx == ultimo && d < RUTA_LLEGADA) {
                HlxRuntime.setField(dir, "x", 0.0);
                HlxRuntime.setField(dir, "y", 0.0);
                pararRuta("fin");
                return Continue;
            }
            var dx = (p.x - hx) / d, dy = (p.y - hy) / d;
            HlxRuntime.setField(dir, "x", dx);
            HlxRuntime.setField(dir, "y", dy);
        } catch (e:Dynamic) {
            emitir("error", {donde: "dirigir", detalle: Std.string(e)});
            pararRuta("error");
        }
        return Continue;
    }

    static function dist(p:{x:Float, y:Float}, x:Float, y:Float):Float
        return Math.sqrt((p.x - x) * (p.x - x) + (p.y - y) * (p.y - y));

    static function cmdRuta(id:Int, archivo:String):Void {
        if (!exigirAlt(id, "ruta")) return;
        var error = iniciarRuta(archivo);
        if (error != null) return resultado(id, "ruta", false, error);
        resultado(id, "ruta", true, ruta.length + " puntos");
    }

    /** Arranca el piloto automatico. Devuelve null si ha empezado, o el motivo del fallo. */
    static function iniciarRuta(archivo:String):String {
        if (archivo == null || archivo == "") archivo = "ruta.json";
        if (archivo.indexOf("/") >= 0 || archivo.indexOf("\\") >= 0 || archivo.indexOf("..") >= 0)
            return "nombre de archivo no valido";
        var p = DIR + "/" + archivo;
        if (!FileSystem.exists(p)) return "no existe " + p;
        var datos:Dynamic = Json.parse(File.getContent(p));
        var puntos:Array<{x:Float, y:Float}> = [];
        for (q in (datos.puntos : Array<Dynamic>)) puntos.push({x: numero(q.x), y: numero(q.y)});
        if (puntos.length < 2) return "la ruta tiene menos de 2 puntos";
        var hero = campo(gameApp, "hero");
        var hx = numero(campo(hero, "posx")), hy = numero(campo(hero, "posy"));
        var d0 = dist(puntos[0], hx, hy);
        if (d0 > RUTA_INICIO_MAX) return "lejos del inicio de la ruta: " + Math.round(d0);
        if (ruta == null) forzarFoco(true);
        ruta = puntos;
        diagDirigir = 0;
        diagPC = 0;
        diagTipos = "";
        rutaIdx = 0;
        rutaInicio = ahora();
        rutaRevision = rutaInicio + RUTA_REVISION;
        rutaMejor = 1e9;
        rutaUltX = hx;
        rutaUltY = hy;
        rutaQuieto = 0;
        emitir("ruta_inicio", {puntos: puntos.length});
        return null;
    }

    /** Se llama cada frame con ruta activa: detecta atascos, desvios y timeout. */
    static function vigilarRuta():Void {
        if (gameApp == null) return pararRuta("fuera_del_mundo");
        var hero = campo(gameApp, "hero");
        if (hero == null) return pararRuta("sin_heroe");
        var hx = numero(campo(hero, "posx")), hy = numero(campo(hero, "posy"));
        var t = ahora();
        if (t - rutaInicio > RUTA_MAX_SEG) return pararRuta("timeout");
        var dFin = dist(ruta[ruta.length - 1], hx, hy);
        if (dFin < rutaMejor) rutaMejor = dFin;
        else if (dFin > rutaMejor + 15) return pararRuta("desvio");
        if (t >= rutaRevision) {
            rutaRevision = t + RUTA_REVISION;
            var mx = 0.0, my = 0.0;
            try { mx = numero(campo(hero, "moveX")); my = numero(campo(hero, "moveY")); } catch (_:Dynamic) {}
            emitir("ruta_diag", {segundos: Math.round((t - rutaInicio) * 10) / 10, dirigir: diagDirigir, pc: diagPC, unidades: diagTipos,
                punto: rutaIdx, x: hx, y: hy, moveX: mx, moveY: my,
                ignorarFoco: (function() { try return Reflect.field(prefsJuego(), "padIgnoreWindowFocus") catch (_:Dynamic) return null; })()});
            var movido = Math.sqrt((hx - rutaUltX) * (hx - rutaUltX) + (hy - rutaUltY) * (hy - rutaUltY));
            rutaUltX = hx;
            rutaUltY = hy;
            if (movido < 1) {
                if (++rutaQuieto >= 3) return pararRuta("atascado");
            } else rutaQuieto = 0;
        }
    }

    static function pararRuta(motivo:String):Void {
        if (ruta == null) return;
        var total = ruta.length;
        ruta = null;
        forzarFoco(false);
        var e = estadoHeroe();
        emitir(motivo == "fin" ? "ruta_fin" : "ruta_parada",
            {motivo: motivo, punto: rutaIdx, puntos: total, x: e.x, y: e.y});
    }

    /** Igual que pulsar la tecla de interactuar: usa el objeto interactuable mas cercano. */
    static function cmdInteractuar(id:Int):Void {
        if (!exigirAlt(id, "interactuar")) return;
        var pc = controladorActual();
        var obj = pc == null ? null : llamar("client.PlayerController", "getClosestInteractible", [pc]);
        if (obj != null) {
            llamar("client.PlayerController", "tryInteract", [pc]);
            return resultado(id, "interactuar", true, tipoDe(obj));
        }
        // El juego solo ofrece lo que se ve en pantalla (isEntInScreen); con la ventana en
        // segundo plano la camara puede no mirar al NPC. Se busca el NPC mas cercano a mano.
        var hero = campo(gameApp, "hero");
        var hx = numero(campo(hero, "posx")), hy = numero(campo(hero, "posy"));
        var mejor:Dynamic = null, mejorD = INTERACCION_MAX;
        for (o in arrayDe(campo(campo(hero, "layer"), "interactibles"))) {
            if (!esTipo(o, "ent.interactible.Npc")) continue;
            var ox = numero(campo(o, "posx")), oy = numero(campo(o, "posy"));
            var d = Math.sqrt((ox - hx) * (ox - hx) + (oy - hy) * (oy - hy));
            if (d < mejorD) { mejorD = d; mejor = o; }
        }
        if (mejor == null) return resultado(id, "interactuar", false, "nada con lo que interactuar cerca");
        llamar("ent.Unit", "requestInteractAction", [hero, mejor]);
        resultado(id, "interactuar", true, tipoDe(mejor) + " (directo, " + Math.round(mejorD * 10) / 10 + ")");
    }

    static inline var INTERACCION_MAX = 8.0;

    /** Elige una opcion del dialogo abierto (DialogBar) por su verbo o texto, p.ej. opcion=Bank.
        Sin opcion, solo lista las opciones disponibles. */
    static function cmdElegirDialogo(id:Int, opcion:String):Void {
        if (!exigirAlt(id, "elegir_dialogo")) return;
        if (dialogoActual == null) return resultado(id, "elegir_dialogo", false, "no hay dialogo abierto");
        var opciones = arrayDe(campo(campo(dialogoActual, "currentDialog"), "choices"));
        var desc = [for (o in opciones) {verb: texto(campo(o, "verb")), text: texto(campo(o, "text")), next: texto(campo(o, "nextStep"))}];
        emitir("dialogo_opciones", {opciones: desc});
        var buscada = opcion.toLowerCase();
        if (buscada == "") return resultado(id, "elegir_dialogo", false, "falta opcion; ver evento dialogo_opciones");
        for (i in 0...opciones.length) {
            var d = desc[i];
            if (d.verb.toLowerCase() == buscada || d.verb.toLowerCase() == "dialog" + buscada
                || d.text.toLowerCase().indexOf(buscada) >= 0 || d.next.toLowerCase().indexOf(buscada) >= 0) {
                llamar("ui.win.DialogBar", "processChoice", [dialogoActual, opciones[i]]);
                return resultado(id, "elegir_dialogo", true, d.verb + " / " + d.text);
            }
        }
        resultado(id, "elegir_dialogo", false, "no encuentro la opcion " + opcion);
    }

    // ---------- Montar (habilidad st.skill.Mount, la de Left Shift) ----------

    static var montarCmd:Int = -1;
    static var montarInicio:Float = 0;

    static function estaMontado():Bool {
        var hero = gameApp == null ? null : campo(gameApp, "hero");
        if (hero == null) return false;
        try return llamar("ent.Hero", "isMounted", [hero]) == true catch (_:Dynamic) return false;
    }

    static function cmdMontar(id:Int):Void {
        if (!exigirAlt(id, "montar")) return;
        if (estaMontado()) return resultado(id, "montar", true, "ya montado");
        var error = pedirMontar();
        if (error != null) return resultado(id, "montar", false, error);
        montarCmd = id;
        montarInicio = ahora();
    }

    /** Pide la habilidad de montura. null si se ha pedido, o el motivo del fallo. */
    static function pedirMontar():String {
        var pc = controladorActual();
        if (pc == null) return "sin controlador de jugador";
        var hero = campo(gameApp, "hero");
        var skill:Dynamic = null;
        var tipos = [];
        for (s in arrayDe(campo(hero, "skills"))) {
            var t = tipoDe(s);
            tipos.push(t + ":" + texto(campo(s, "kind")));
            if (skill == null && t == "st.skill.Mount") skill = s;
        }
        if (skill == null) {
            emitir("habilidades", {lista: tipos});
            return "no encuentro la habilidad de montura";
        }
        var razon = llamar("client.UnitController", "requestSkill", [pc, skill, null]);
        if (rechazado(razon)) return "rechazado: " + texto(razon);
        return null;
    }

    // ---------- Preparacion automatica al entrar (entrar preparar=1) ----------
    // Nada mas cargar el mundo: equipa montura -> monta -> (lore cerrado) -> ruta.
    // Sin esperar al bot: avisa con el evento "preparado" {ok, detalle, segundos}.

    static inline var PREP_NADA = 0;
    static inline var PREP_CARGA = 1;     // esperando a que termine la carga del mundo
    static inline var PREP_EQUIPO = 2;    // esperando el callback de equipar montura
    static inline var PREP_MONTAR = 3;    // esperando a estar montado
    static inline var PREP_RUTA = 4;      // esperando a que se cierre el lore para arrancar la ruta
    static var prep:Int = PREP_NADA;
    static var prepInicio:Float = 0;
    static var prepFase:Float = 0;
    static var prepUltimoMontar:Float = 0;
    static var prepCargado:Float = 0;
    static var loreVisto:Bool = false;

    static function ahora():Float return haxe.Timer.stamp();

    static function finPrep(ok:Bool, detalle:String):Void {
        prep = PREP_NADA;
        emitir("preparado", {ok: ok, detalle: detalle, segundos: Math.round((ahora() - prepInicio) * 10) / 10});
    }

    static function fasePrep(nueva:Int):Void {
        prep = nueva;
        prepFase = ahora();
    }

    static function vigilarPreparacion():Void {
        var t = ahora();
        if (t - prepFase > (prep == PREP_CARGA ? 60 : 20)) return finPrep(false, "timeout en la fase " + prep);
        if (gameApp == null) return;
        switch prep {
            case PREP_CARGA:
                var hero = campo(gameApp, "hero");
                if (hero == null || nombreHeroe() == "") return;
                var cargando = true;
                try cargando = llamar("GameApp", "get_isLoading", [gameApp]) == true catch (_:Dynamic) {}
                if (cargando) return;
                if (!heroeEsAlt()) return finPrep(false, "el heroe no es un alt: " + nombreHeroe());
                prepCargado = t;
                fasePrep(PREP_EQUIPO);
                equiparMontura(function(ok:Bool, detalle:String) {
                    if (prep != PREP_EQUIPO) return;
                    if (!ok) return finPrep(false, "equipar montura: " + detalle);
                    fasePrep(PREP_MONTAR);
                    prepUltimoMontar = 0;
                });
            case PREP_EQUIPO:
                // espera al callback
            case PREP_MONTAR:
                if (estaMontado()) return fasePrep(PREP_RUTA);
                if (t - prepUltimoMontar > 1.0) {   // pide la habilidad (y reintenta cada segundo)
                    prepUltimoMontar = t;
                    var error = pedirMontar();
                    if (error != null && error.indexOf("rechazado") < 0) return finPrep(false, "montar: " + error);
                }
            case PREP_RUTA:
                // El cartel de lore bloquea los controles: se espera a que se cierre
                // (o 3 s tras la carga si no ha aparecido).
                if (lorePendiente != null) return;
                if (!loreVisto && t - prepCargado < 3) return;
                var error = iniciarRuta("ruta.json");
                if (error != null) return finPrep(false, "ruta: " + error);
                finPrep(true, "ruta iniciada");
            default:
        }
    }

    static function vigilarMontar():Void {
        if (estaMontado()) {
            var id = montarCmd;
            montarCmd = -1;
            return resultado(id, "montar", true, "montado");
        }
        if (ahora() - montarInicio > MONTAR_MAX_SEG) {
            var id = montarCmd;
            montarCmd = -1;
            resultado(id, "montar", false, "timeout: no se ha montado");
        }
    }

    // ---------- Estado del heroe ----------

    static function estadoHeroe():Dynamic {
        var hero = gameApp == null ? null : campo(gameApp, "hero");
        if (hero == null) return {enMundo: false};
        var montado = false;
        try montado = llamar("ent.Hero", "isMounted", [hero]) == true catch (_:Dynamic) {}
        return {
            enMundo: true,
            nombre: nombreHeroe(),
            esAlt: heroeEsAlt(),
            x: numero(campo(hero, "posx")),
            y: numero(campo(hero, "posy")),
            z: numero(campo(hero, "posz")),
            rot: numero(campo(hero, "rotationZ")),
            montado: montado,
            stashAbierto: ventanaBanco != null,
            ruta: ruta == null ? -1 : rutaIdx,
            frame: frame
        };
    }

    static function escribirPosicion():Void {
        try {
            File.saveContent(DIR + "/pos.json.tmp", Json.stringify(estadoHeroe()));
            if (FileSystem.exists(DIR + "/pos.json")) FileSystem.deleteFile(DIR + "/pos.json");
            FileSystem.rename(DIR + "/pos.json.tmp", DIR + "/pos.json");
        } catch (_:Dynamic) {}
    }

    static function nombreHeroe():String
        return gameApp == null ? "" : texto(campo(campo(gameApp, "me"), "name"));

    static function heroeEsAlt():Bool {
        var n = nombreHeroe();
        return n != "" && lista(config.nombresAlts).indexOf(n) >= 0;
    }

    // =====================================================================
    // Alijo: propuesta de 2 piezas (modo 0, ventana de elegir)
    // =====================================================================

    @:hlx.postfix(st.skill.GainItem.rpcProposeDropitem__impl)
    static function alProponer(instance:Dynamic, items:Dynamic, result:Void):Void {
        if (!config.enabled) return;
        gainItemActual = instance;
        try {
            var l:Array<Dynamic> = [];
            var hayObjetivo = false;
            var i = 0;
            for (entrada in arrayDe(items)) {
                var info = describir(campo(entrada, "item"));
                info.indice = i;
                if (info.objetivo) hayObjetivo = true;
                l.push(info);
                i++;
            }
            var origen = texto(campo(campo(instance, "originItem"), "kind"));
            ultimasPropuestas = l;
            emitir("propuesta", {origen: origen, items: l, hayObjetivo: hayObjetivo});
        } catch (e:Dynamic) {
            emitir("error", {donde: "propuesta", detalle: Std.string(e)});
        }
    }

    @:hlx.postfix(ui.notify.ItemGain.init)
    static function alRecibir(instance:Dynamic, result:Void):Void {
        if (!config.enabled) return;
        try {
            var data = campo(instance, "item");
            var info = describir(campo(data, "item"));
            if (info.id == "") info.id = texto(campo(data, "kind"));
            emitir("recibido", info);
        } catch (e:Dynamic) {
            emitir("error", {donde: "recibido", detalle: Std.string(e)});
        }
    }

    // =====================================================================
    // Utilidades
    // =====================================================================

    static function describir(item:Dynamic):Dynamic {
        var id = texto(campo(item, "kind"));
        var flagsVal = Std.parseInt(texto(campo(campo(item, "flags"), "value")));
        if (flagsVal == null) flagsVal = 0;
        var prismatic = (flagsVal & FLAG_PRISMATIC) != 0;
        var bonus = texto(campo(item, "infusionBonusStat"));
        var buscados = lista(config.objetivos);
        var okPieza = buscados.length == 0 || buscados.indexOf(id) >= 0;
        var okPrism = !config.requierePrismatic || prismatic;
        var okBonus = config.bonus == null || StringTools.trim(config.bonus) == ""
            || StringTools.trim(config.bonus) == bonus;
        // 0.18: rareza real del objeto (las armas la tiran al generarse: st.item.Weapon.rarity);
        // si no la tiene, la de sus datos
        var rareza = "";
        try rareza = texto(campo(item, "rarity")) catch (_:Dynamic) {}
        if (rareza == "" || rareza == "null")
            try rareza = texto(campo(campo(item, "inf"), "rarity")) catch (_:Dynamic) {}
        if (rareza == "null") rareza = "";
        return {
            indice: -1,
            id: id,
            nombre: nombreDe(item),
            rareza: rareza,
            prismatic: prismatic,
            flawless: (flagsVal & FLAG_FLAWLESS) != 0,
            bonus: bonus,
            flagsRaw: flagsVal,
            objetivo: id != "" && okPieza && okPrism && okBonus
        };
    }

    static function buscarItem(inv:Dynamic, kind:String):Int {
        if (inv == null) return -1;
        var n = entero(llamar("st.Inventory", "getTotalSlots", [inv]), 0);
        for (i in 0...n) {
            var it = llamar("st.Inventory", "getItem", [inv, i]);
            if (it != null && texto(campo(it, "kind")) == kind) return i;
        }
        return -1;
    }

    static function nombreDePersonaje(p:Dynamic):String return texto(campo(campo(p, "header"), "name"));

    static function resumenPersonaje(p:Dynamic):Dynamic {
        var h = campo(p, "header");
        return {nombre: texto(campo(h, "name")), nivel: entero(campo(h, "level"), -1),
            clase: texto(campo(h, "kind")), heroID: texto(campo(p, "heroID"))};
    }

    static function cambiarEscena(nueva:String):Void {
        escena = nueva;
        ultimasPropuestas = [];
        emitir("escena", {});
    }

    static function lista(csv:String):Array<String> {
        var out:Array<String> = [];
        for (p in (csv == null ? "" : csv).split(",")) {
            var t = StringTools.trim(p);
            if (t != "") out.push(t);
        }
        return out;
    }

    static function emitir(tipo:String, datos:Dynamic):Void {
        seq++;
        var ev:Dynamic = {
            seq: seq,
            ts: Date.now().getTime(),
            tipo: tipo,
            escena: escena,
            propuestas: ultimasPropuestas,
            datos: datos
        };
        var linea = Json.stringify(ev);
        trace("[mod-utils] " + linea);
        try {
            File.saveContent(DIR + "/estado.json.tmp", linea);
            if (FileSystem.exists(DIR + "/estado.json")) FileSystem.deleteFile(DIR + "/estado.json");
            FileSystem.rename(DIR + "/estado.json.tmp", DIR + "/estado.json");
            var out = File.append(DIR + "/eventos.jsonl", false);
            out.writeString(linea + "\n");
            out.close();
        } catch (_:Dynamic) {}
    }

    static function tipoDe(obj:Dynamic):String {
        try return hl.Type.getDynamic(obj).getTypeName() catch (_:Dynamic) return "";
    }

    static function esTipo(obj:Dynamic, nombre:String):Bool {
        if (obj == null) return false;
        try {
            var t = hl.Type.getDynamic(obj);
            while (t != null && t.kind == HObj) {
                if (t.getTypeName() == nombre) return true;
                t = t.getSuper();
            }
        } catch (_:Dynamic) {}
        return false;
    }

    static function campo(obj:Dynamic, nombre:String):Dynamic {
        if (obj == null) return null;
        try return HlxRuntime.resolveField(obj, nombre) catch (_:Dynamic) {}
        try return Reflect.field(obj, nombre) catch (_:Dynamic) {}
        return null;
    }

    static function texto(v:Dynamic):String return v == null ? "" : Std.string(v);

    static function numero(v:Dynamic):Float {
        var n = Std.parseFloat(texto(v));
        return Math.isNaN(n) ? 0 : n;
    }

    static function entero(v:Dynamic, def:Int):Int {
        var n = Std.parseInt(texto(v));
        return n == null ? def : n;
    }

    static function miembro(tipo:String, nombre:String):ResolvedMember {
        var key = tipo + "." + nombre;
        if (members.exists(key)) return members[key];
        var t = HlxRuntime.resolveType(tipo);
        if (t == null) return null;
        var m = HlxRuntime.resolveMember(t, nombre);
        if (m != null) members[key] = m;
        return m;
    }

    /** Llama a un metodo de instancia del juego: args[0] es la instancia. */
    static function llamar(tipo:String, nombre:String, args:Array<Dynamic>):Dynamic {
        var m = miembro(tipo, nombre);
        if (m == null) throw "no existe " + tipo + "." + nombre;
        return HlxRuntime.callResolved(m, args);
    }

    static var strFromUCS2:ResolvedMember = null;

    /**
     * Cada modulo HL tiene su propia clase String: un String del mod no se puede
     * serializar ni guardar en campos del juego. Se crea uno nativo del juego con
     * su propio String.fromUCS2 (los bytes UCS2 si son compartibles).
     */
    @:access(String)
    static function strJuego(s:String):Dynamic {
        if (s == null) return null;
        if (strFromUCS2 == null) {
            var t = HlxRuntime.resolveType("String");
            if (t == null) throw "no encuentro el tipo String del juego";
            strFromUCS2 = HlxRuntime.resolveStaticMember(t, "fromUCS2");
            if (strFromUCS2 == null) throw "no encuentro String.fromUCS2 del juego";
        }
        return HlxRuntime.callResolved(strFromUCS2, [s.bytes]);
    }

    static function nombreDe(item:Dynamic):String {
        if (item == null) return "";
        try return texto(llamar("st.Item", "getName", [item])) catch (_:Dynamic) return "";
    }

    /** Los arrays del juego no se castean: se leen con su propio getDyn. */
    static function arrayDe(value:Dynamic):Array<Dynamic> {
        var out:Array<Dynamic> = [];
        if (value == null) return out;
        var n = Std.parseInt(texto(campo(value, "length")));
        if (n == null || n <= 0) return out;
        var m = miembro(tipoDe(value), "getDyn");
        if (m == null) return out;
        for (i in 0...n) out.push(HlxRuntime.callResolved(m, [value, i]));
        return out;
    }
}
