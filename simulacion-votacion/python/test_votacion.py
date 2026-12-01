import statistics
from agent import *


def correr(**kw):
    m = Votacion(**kw)
    while m.running and m.steps < 2000:
        m.step()
    return m


def test_edades_en_rango():
    m = Votacion(n=2000, seed=1)
    edades = [a.edad for a in m.agents]
    assert min(edades) == 18 and max(edades) == 80


def test_perfil_por_edad():
    m = Votacion(n=500, seed=2)
    for a in m.agents:
        assert (a.perfil == ADULTO_MAYOR) == (a.edad >= EDAD_MAYOR)


def test_ine_independiente_de_edad():
    m = Votacion(n=6000, prob_ine=0.8, seed=3)
    jov = [a.tiene_ine for a in m.agents if a.edad < 40]
    vie = [a.tiene_ine for a in m.agents if a.edad >= 60]
    assert abs(sum(jov) / len(jov) - 0.8) < 0.03
    assert abs(sum(vie) / len(vie) - 0.8) < 0.03


def test_hora_por_edad():
    m = Votacion(n=4000, pasos_por_hora=6, seed=4)
    def hora(a): return HORA_APERTURA + a.paso_llegada / 6
    jov = [hora(a) for a in m.agents if a.edad <= 30]
    vie = [hora(a) for a in m.agents if a.edad >= 65]
    # los jóvenes llegan en promedio más tarde que los mayores
    assert statistics.mean(jov) > statistics.mean(vie) + 2
    # mayoría de jóvenes llega 16-18h, mayoría de mayores 8-16h
    assert sum(h >= 16 for h in jov) / len(jov) > 0.55
    assert sum(h < 16 for h in vie) / len(vie) > 0.85
    # hay excepciones en ambos sentidos (no es regla estricta)
    assert any(h < 16 for h in jov)
    assert any(h >= 16 for h in vie)
    # todos llegan dentro del horario
    assert all(HORA_APERTURA <= hora(a) < HORA_CIERRE for a in m.agents)


def test_nadie_llega_antes_de_su_paso():
    m = Votacion(n=80, seed=5)
    while m.running and m.steps < 500:
        m.step()
        for a in m.agents:
            if a.llego_en is not None:
                assert a.llego_en - 1 >= a.paso_llegada


def test_termina_y_todos_con_ine_votan():
    m = correr(n=80, prob_ine=0.7, seed=6)
    assert not m.votacion_cancelada
    assert all(a.ya_voto for a in m.agents if a.tiene_ine)
    assert all(a.estado == RECHAZADO for a in m.agents if not a.tiene_ine)
    assert sum(m.votos) == sum(a.tiene_ine for a in m.agents)


def test_no_termina_antes_de_llegadas_tardias():
    # nadie con INE: antes terminaba en el paso 1
    m = correr(n=40, prob_ine=0.0, seed=7)
    assert m.steps > 40


def test_mayores_pasan_adelante():
    m = Votacion(n=0, seed=8)
    # armamos una fila a mano
    j = Votante(m, True, 0, HOMBRE, 25, 0)
    v = Votante(m, True, 0, HOMBRE, 70, 0)
    j.estado = EN_FILA
    j.llego_en = 0
    m.fila.append(j)
    v.paso_llegada = 0
    m.step()
    assert m.mesas[0] is v or list(m.fila)[0] is v


def test_mayor_tarda_mas():
    m = Votante(Votacion(n=0, seed=1), True, 0, MUJER, 75, 0)
    assert m.turnos_votar == TURNOS_VOTAR_MAYOR
    assert Votante(Votacion(n=0, seed=1), True, 0, MUJER, 30, 0).turnos_votar == TURNOS_VOTAR


def test_soborno_total():
    m = correr(n=60, prob_ine=1.0, prob_soborno=1.0, prob_acepta_soborno=1.0,
               candidato_soborno=1, n_candidatos=3, seed=9)
    assert m.votos[1] == 60 and m.votos[0] == 0 and m.votos[2] == 0


def test_viento_una_casilla_cancela():
    m = correr(n=60, n_casillas=1, prob_viento=1.0, seed=10)
    assert m.votacion_cancelada and not m.running


def test_viento_varias_casillas_deshabilita_una_y_sigue():
    m = Votacion(n=60, n_casillas=3, prob_viento=0.0, seed=11)
    m.prob_viento = 1.0
    m.step()
    assert sum(m.casilla_activa) == 2 and not m.votacion_cancelada
    m.prob_viento = 0.0
    while m.running and m.steps < 2000:
        m.step()
    assert all(a.ya_voto for a in m.agents if a.tiene_ine)


def test_registro_consistente():
    m = correr(n=30, seed=12)
    assert len(m.registro) == m.steps + 1
    assert m.registro[-1]["hora"] >= "08:00"
    assert "edad" in m.registro[-1]["agentes"][0]



def test_viento_forzado_una_casilla_cancela():
    m = correr(n=60, n_casillas=1, pasos_viento=[20], seed=21)
    assert m.votacion_cancelada and not m.running
    assert [e["tipo"] for e in m.eventos if e["tipo"].startswith("viento")] == ["viento_cancela"]
    assert m.steps == 21          # se detiene justo en el paso del viento


def test_viento_forzado_dos_casillas_deshabilita_una():
    m = correr(n=60, n_casillas=2, pasos_viento=[20], seed=22)
    assert not m.votacion_cancelada
    ev = [e for e in m.eventos if e["tipo"] == "viento_casilla"]
    assert len(ev) == 1 and ev[0]["casilla"] in (0, 1)
    assert sum(m.casilla_activa) == 1
    assert all(a.ya_voto for a in m.agents if a.tiene_ine)


def test_dos_vientos_deshabilita_y_luego_cancela():
    m = correr(n=60, n_casillas=2, pasos_viento=[20, 40], seed=23)
    tipos = [e["tipo"] for e in m.eventos if e["tipo"].startswith("viento")]
    assert tipos == ["viento_casilla", "viento_cancela"] and m.votacion_cancelada


def test_viento_no_ocurre_sin_prob_ni_pasos():
    m = correr(n=60, n_casillas=2, seed=24)
    assert not [e for e in m.eventos if e["tipo"].startswith("viento")]

if __name__ == "__main__":
    import sys
    fallos = 0
    for nombre, f in list(globals().items()):
        if nombre.startswith("test_"):
            try:
                f(); print("OK   ", nombre)
            except Exception as e:
                fallos += 1; print("FALLA", nombre, repr(e))
    sys.exit(fallos)
