# Simulación de casilla electoral

Modelo basado en agentes (Mesa, Python) de una casilla electoral mexicana, con replay en 3D en Unity.

## Estructura
- `python/` – modelo Mesa (`agent.py`), dashboard (`app.py`), exportador (`exportar.py`), pruebas.
- `unity/` – proyecto de Unity que reproduce `registro.json`.

## Uso
1. `cd python && pip install mesa solara`
2. Genera un escenario: `python exportar.py viento_todas` (opciones: normal, viento_una_casilla, viento_cancela, viento_doble, viento_todas)
3. Copia `registro.json` a `unity/Assets/StreamingAssets/`
4. Abre `unity/` con Unity y dale Play.

## Assets externos
Human Basic Motions FREE (Asset Store) no está incluido: descárgalo desde tu cuenta e impórtalo en `unity/Assets/`.
