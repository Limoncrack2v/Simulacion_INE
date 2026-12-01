import json
import sys
from agent import Votacion

# Escenarios de prueba. Uso:  python exportar.py viento_cancela
# Los pasos de viento son fijos para que la prueba siempre se vea igual.
BASE = dict(n=60, prob_ine=0.85, n_mesas=2, n_casillas=2, n_candidatos=3,
            pasos_por_hora=6, prob_soborno=0.2, prob_acepta_soborno=0.5, seed=1)

ESCENARIOS = {
    "normal":             dict(),                                              # sin viento
    "viento_una_casilla": dict(n_casillas=3, pasos_viento=[35]),               # se vuela 1 de 3 casillas
    "viento_cancela":     dict(n_casillas=1, pasos_viento=[35]),               # 1 casilla: se cancela
    "viento_doble":       dict(n_casillas=2, pasos_viento=[25, 50]),           # se vuela una y luego se cancela
    "viento_todas":       dict(n_casillas=3, pasos_viento=[30, 40, 50]),       # se vuelan las 3, una por una, y se cancela
}

nombre = sys.argv[1] if len(sys.argv) > 1 else "normal"
if nombre not in ESCENARIOS:
    sys.exit("Escenario desconocido. Opciones: " + ", ".join(ESCENARIOS))

modelo = Votacion(**{**BASE, **ESCENARIOS[nombre]})
while modelo.running and modelo.steps < 1000:
    modelo.step()

datos = {
    "config": {
        "n_mesas": len(modelo.mesas),
        "n_casillas": len(modelo.casillas),
        "n_candidatos": modelo.n_candidatos,
        "pasos_por_hora": modelo.pasos_por_hora,
        "cancelada": modelo.votacion_cancelada,
    },
    "pasos": modelo.registro,
    "eventos": modelo.eventos,
}

with open("registro.json", "w", encoding="utf-8") as f:
    json.dump(datos, f, ensure_ascii=False)

viento = [e for e in modelo.eventos if e["tipo"].startswith("viento")]
print(f"[{nombre}] {modelo.steps} pasos | cancelada={modelo.votacion_cancelada} | eventos de viento: {viento}")
