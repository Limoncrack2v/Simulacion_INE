from mesa.visualization import SolaraViz, make_plot_component
from agent import Votacion

model_params = {
    "n": {"type": "SliderInt", "value": 80, "label": "Votantes", "min": 10, "max": 300, "step": 5},
    "prob_ine": {"type": "SliderFloat", "value": 0.85, "label": "Prob. de tener INE", "min": 0.0, "max": 1.0, "step": 0.05},
    "n_mesas": {"type": "SliderInt", "value": 2, "label": "Mesas de INE", "min": 1, "max": 6, "step": 1},
    "n_casillas": {"type": "SliderInt", "value": 2, "label": "Casillas", "min": 1, "max": 6, "step": 1},
    "n_candidatos": {"type": "SliderInt", "value": 3, "label": "Candidatos", "min": 2, "max": 5, "step": 1},
    "prob_mujer": {"type": "SliderFloat", "value": 0.5, "label": "Prob. mujer", "min": 0.0, "max": 1.0, "step": 0.05},
    "pasos_por_hora": {"type": "SliderInt", "value": 6, "label": "Pasos por hora", "min": 2, "max": 12, "step": 1},
    "prob_soborno": {"type": "SliderFloat", "value": 0.0, "label": "Prob. de ofrecer soborno", "min": 0.0, "max": 1.0, "step": 0.05},
    "prob_acepta_soborno": {"type": "SliderFloat", "value": 0.5, "label": "Prob. de aceptar soborno", "min": 0.0, "max": 1.0, "step": 0.05},
    "candidato_soborno": {"type": "SliderInt", "value": 0, "label": "Candidato que soborna (0 = el primero)", "min": 0, "max": 4, "step": 1},
    "prob_viento": {"type": "SliderFloat", "value": 0.0, "label": "Prob. de viento por paso", "min": 0.0, "max": 0.1, "step": 0.005},
}

PlotFila = make_plot_component({"En fila": "tab:orange"})
PlotLlegadas = make_plot_component({"Llegadas": "tab:purple"})          # llegadas por paso (se ve la curva por hora)
PlotEdad = make_plot_component({"Edad promedio llegados": "tab:brown"})
PlotProgreso = make_plot_component({"Ya votaron": "tab:green", "Rechazados": "tab:red"})
PlotOcupacion = make_plot_component({"Mesas ocupadas": "tab:blue", "Casillas ocupadas": "tab:cyan"})
PlotCandidatos = make_plot_component({f"Candidato {i + 1}": c for i, c in enumerate(
    ["tab:blue", "tab:orange", "tab:green", "tab:red", "tab:purple"])})
PlotEspera = make_plot_component({"Espera promedio": "tab:gray"})
PlotGenero = make_plot_component({"Mujeres que votaron": "tab:pink", "Hombres que votaron": "tab:blue"})
PlotRechazados = make_plot_component({"Mujeres rechazadas": "tab:pink", "Hombres rechazados": "tab:blue"})
PlotCasillas = make_plot_component({"Casillas activas": "tab:olive"})
PlotSobornos = make_plot_component({"Sobornos aceptados": "tab:red"})

modelo = Votacion()

page = SolaraViz(
    modelo,
    components=[PlotFila, PlotLlegadas, PlotEdad, PlotProgreso, PlotOcupacion, PlotCandidatos,
                PlotEspera, PlotGenero, PlotRechazados, PlotCasillas, PlotSobornos],
    model_params=model_params,
    name="Casilla electoral",
)