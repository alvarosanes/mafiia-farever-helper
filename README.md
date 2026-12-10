# Mafiia Farever Helper

Rerollea los caches de **Farever** (Hero Gear Cache II, Chaotic Gear Cache II, Hero/Chaotic Weapon
Cache II) con personajes desechables hasta que salga la pieza que buscas. Cuando sale, te avisa y deja
la ventana de elección abierta en el juego: **la pieza la eliges tú**.

![Vista principal](capturas/principal.png)

| Estadísticas | Fichas de las piezas |
|---|---|
| ![Estadísticas](capturas/estadisticas.png) | ![Fichas de piezas](capturas/piezas.png) |

![Ajustes](capturas/ajustes.png)

## Descarga

Descarga `Mafiia-Farever-Helper.zip` de la última versión en **[Releases](../../releases/latest)**,
extráelo y sigue el `LEEME.txt` que va dentro.

## Qué necesitas

1. Windows 10 u 11 y Farever instalado desde Steam.
2. **HLX Core**, el cargador de mods de Farever (se instala con Vortex desde Nexus Mods).
3. **Python 3** ([python.org](https://www.python.org/downloads/)), marcando *"Add python.exe to PATH"*.
4. El cache que quieras rerollear, guardado en el banco (stash) compartido de la cuenta.
5. Al menos 2 huecos libres de personaje (como mucho 6 personajes tuyos; la cuenta admite 8).
6. Una montura en la colección de la cuenta.

La app comprueba todo esto y, si falta algo, te dice qué es y qué hacer.

## Uso rápido

1. Abre `Mafiia Farever Helper.exe`. Con el juego **cerrado**, pulsa **Instalar mod**.
2. Abre el juego y quédate en la selección de personaje.
3. Elige cache, clase y piezas (bonus de infusión y Prismatic). El buscador entiende abreviaturas.
4. Pulsa **Iniciar**.

### Modo Wifi

En **Ajustes → Wifi** el bot usa el stash a distancia: saca, abre y devuelve el cache desde el punto de
aparición, sin montura, ruta ni banco (~16 s por intento en vez de ~35 s). Apagado, hace la ruta de
siempre hasta el banco.

### Sonido al encontrar pieza

En **Ajustes → Sonido al encontrar pieza** puedes elegir tu propio archivo de audio (mp3, wav, wma, m4a)
en lugar del pitido, ajustar el volumen y probarlo. El bot lo usa al momento, sin reiniciar.

> **Importante:** el bot crea y borra solo personajes llamados `111`, `222`, `333` y `444` de nivel 5
> o menos: no uses esos nombres. La clase que eliges en la app es la de los personajes que crea el bot.
> Úsalo bajo tu responsabilidad: automatizar acciones puede ir contra las normas del juego.

## Actualizar

1. Para el bot (*Parar tras este intento*) y cierra la app.
2. Extrae el `.zip` nuevo **encima** de la carpeta de la app (reemplazando archivos): se conservan el
   historial, la selección y los ajustes.
3. Abre la app: si el mod ha cambiado, avisa con **Hay que actualizar el mod**. Cierra el juego y pulsa
   **Actualizar mod**; instala la versión nueva y quita restos de versiones anteriores (`cofre-watcher`).

## Estructura

| Carpeta | Qué es |
|---|---|
| `app/` | La app de escritorio (WPF, C# 5). `compilar.ps1` la compila con el compilador de C# que trae Windows (.NET Framework 4.8). |
| `bot/` | El bot en Python (`bucle.py`) que habla con el mod (`cw.py`), el catálogo de piezas y la ruta hasta el Guild Merchant. |
| `mod/mod-utils/` | Código del mod para HLX (Haxe → HashLink). `mod/pkg/` es el mod ya compilado que instala la app. |
| `empaquetar.ps1` | Genera el `.zip` para Releases. |

### Compilar

- App: `app\compilar.ps1` (genera `Mafiia Farever Helper.exe` en la raíz).
- Mod: Haxe + el runtime de HLX Core (`compile.hxml` espera `hlx-core-main` en `..\..\dl\`).
- Paquete: `.\empaquetar.ps1` → `dist\Mafiia-Farever-Helper.zip`.
