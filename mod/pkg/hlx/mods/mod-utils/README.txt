Mod Utils (v0.21) - mod de Mafiia Farever Helper: lee el alijo y ejecuta comandos del bot
=====================================================================================

Instalacion
  Con el juego CERRADO, extrae el zip en la carpeta de Farever (la que tiene
  Farever.exe). Queda en: hlx/mods/mod-utils/mod-utils.hl
  Requiere HLX Core.

Ficheros (en hlx/config/mod-utils/)
  config.json    configuracion (se lee al arrancar el juego)
  estado.json    ultimo evento
  eventos.jsonl  historial, una linea por evento
  pos.json       posicion/estado del heroe (cada 0,15 s)
  comando.json   lo escribe el bot: {"id":N,"accion":"..."}; respuesta = evento "resultado"
  Tambien sale en hlx/logs/hlx.log con el prefijo [mod-utils].

Eventos
  inicio, escena, personajes, heroe, ventana, stash_abierto, inventario_abierto
  propuesta   items[{indice,id,nombre,rareza,prismatic,flawless,bonus,flagsRaw,objetivo}], hayObjetivo
  recibido    notificacion de objeto obtenido
  borrando    {nombre,nivel,heroID,clase} antes de pedir el borrado de un alt
  resultado   {id,accion,ok,detalle}
  error

Comandos (bot/cw.py <accion> [k=v])
  ping, personajes, crear_alt [nombre=222], borrar_alt heroID=N, entrar nombre=111 [preparar=1], borrar_alts, salir,
  equipar_montura, sacar_alijo [remoto=1], abrir_alijo, cerrar_propuesta, devolver_alijo [remoto=1],
  bancos                     (0.21) lista hero.loadout.banks y donde esta el alijo; remoto=1 = sin abrir el banco (experimental)
  estado_heroe,
  ruta [archivo=ruta.json]   recorre los puntos de hlx/config/mod-utils/ruta.json
                             (eventos ruta_fin / ruta_parada{motivo})
  parar_ruta
  interactuar                como la tecla de interactuar (objeto mas cercano)
  montar                     usa la habilidad de montura (como Left Shift)
  elegir_dialogo opcion=Bank elige una opcion del dialogo abierto (evento dialogo_opciones)
  Las acciones en el mundo solo funcionan si el heroe es un alt (nombresAlts).
  borrar_alts solo borra nombres exactos de nombresAlts con nivel <= nivelMaxBorrar.

Novedades 0.20: el mod pasa a llamarse Mod Utils (antes cofre-watcher). Instalar desde la app
  quita el cofre-watcher viejo.

Novedades 0.19: los plazos (ruta, atascos, montar, crear) y la lectura de comandos van por
  tiempo real, no por frames: funciona igual a cualquier FPS.

Novedades 0.18: cualquier comando acepta alijo= y clase= y cambia la config en caliente
  (la app Mafiia Farever Helper.exe los manda en cada comando).
  Los items de la propuesta incluyen 'rareza' (las armas la sortean al generarse).

Configuracion
  objetivos          ids separados por comas (vacio = cualquier pieza)
  requierePrismatic  true/false
  bonus              CritChanceRating | FervorRating | ArmorPenetrationRating |
                     SpellPenetrationRating | "" (cualquiera)
  nombresAlts        "111,222,333,444"
  nivelMaxBorrar     5
  clase              Mage
  "objetivo": true solo si la pieza cumple las tres condiciones.

Objetivos por defecto: Veil of the Sea Goddess, Beacons of the One True Cart,
Gloves of the Monastery, Treads of the Oracle; Prismatic y bonus Critical.

Piezas de mago del Hero Gear Cache II (HM_Gear_Cache_35) y bonus posibles
(el juego descarta como bonus el secundario que la pieza ya trae):
  Head_EManfish_Wiz       Veil of the Sea Goddess           Crit/Fervor/ArmorPen
  Head_EBee_AssWiz        Hiveracer's Visor                 Crit/ArmorPen/MagicPen
  Chest_EManfish_FigWiz   Warplate of the Meropsian Reef    Crit/Fervor
  Shoulders_EKobold_Wiz   Beacons of the One True Cart      Crit/Fervor/ArmorPen
  Shoulders_EBee_Wiz      Swarm Radiance                    Crit/ArmorPen/MagicPen
  Waist_EManfish_WizCle   Seaweed Waistwrap                 Crit/ArmorPen
  Legs_EKobold_AssWiz     Pants of the First Scout          Crit/Fervor
  Legs_EBee_WizCle        Honeywalker's Treads              Crit/ArmorPen
  Back_EManfish_AssWiz    Cloak of the Fifth Wave Apostle   Fervor/ArmorPen  (nunca Crit)
  Hands_ECrimson_Wiz      Gloves of the Monastery           Fervor/ArmorPen/MagicPen (nunca Crit)
  Feet_ECrimson_Wiz       Treads of the Oracle              Fervor/ArmorPen/MagicPen (nunca Crit)
  (Fireproof Overseer's Pants = Legs_EKobold_Wiz: no sale en este alijo, solo en Ratsar_HM)

Desinstalar: borra hlx/mods/mod-utils y hlx/config/mod-utils.

