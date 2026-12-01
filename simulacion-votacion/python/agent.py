import mesa
from collections import deque

# ---------- Estados ----------
LLEGANDO = "llegando"
EN_FILA = "en_fila"
EN_REVISION = "en_revision"
VOTANDO = "votando"
YA_VOTO = "ya_voto"
RECHAZADO = "rechazado"

# ---------- Perfiles / género ----------
NORMAL = "normal"
ADULTO_MAYOR = "adulto_mayor"
HOMBRE = "hombre"
MUJER = "mujer"

MAX_CANDIDATOS = 5

# ---------- Tiempos (en pasos) ----------
TURNOS_REVISION = 2
TURNOS_VOTAR = 1
TURNOS_VOTAR_MAYOR = 3

# ---------- Reloj y edades ----------
HORA_APERTURA = 8      # 8:00 am
HORA_CIERRE = 18       # 6:00 pm
EDAD_MIN = 18
EDAD_MAX = 80
EDAD_MAYOR = 60        # desde esta edad es "adulto mayor"

# Probabilidad de ser "de tarde" según la edad (lineal entre los extremos)
P_TARDE_JOVEN = 0.75   # a los 18 años: 75% llega tarde (16-18 h), 25% llega de día
P_TARDE_MAYOR = 0.05   # a los 80 años: 5% llega tarde, 95% llega de 8 a 16 h


def prob_tarde(edad):
    """Probabilidad de que una persona de esa edad llegue por la tarde."""
    t = (edad - EDAD_MIN) / (EDAD_MAX - EDAD_MIN)      # 0 = joven, 1 = viejo
    return P_TARDE_JOVEN + t * (P_TARDE_MAYOR - P_TARDE_JOVEN)


def hora_formato(hora):
    h = int(hora)
    m = int((hora - h) * 60)
    return f"{h:02d}:{m:02d}"


class Votante(mesa.Agent):
    def __init__(self, model, tiene_ine, preferencia, genero, edad, paso_llegada):
        super().__init__(model)
        self.tiene_ine = tiene_ine
        self.preferencia = preferencia
        self.genero = genero
        self.edad = edad
        self.paso_llegada = paso_llegada            # paso en el que va a llegar
        self.perfil = ADULTO_MAYOR if edad >= EDAD_MAYOR else NORMAL
        self.turnos_votar = TURNOS_VOTAR_MAYOR if self.perfil == ADULTO_MAYOR else TURNOS_VOTAR
        self.comprado_por = None                    # candidato que lo sobornó
        self.voto = None
        self.estado = LLEGANDO
        self.ya_voto = False
        self.turnos_restantes = 0
        self.llego_en = None
        self.entro_mesa_en = None


def espera_promedio(model):
    esperas = [a.entro_mesa_en - a.llego_en
               for a in model.agents
               if a.entro_mesa_en is not None]
    if len(esperas) == 0:
        return 0
    return sum(esperas) / len(esperas)


def edad_promedio_llegados(model):
    edades = [a.edad for a in model.agents if a.estado != LLEGANDO]
    return sum(edades) / len(edades) if edades else 0


class Votacion(mesa.Model):
    def __init__(self, n=60, prob_ine=0.85, n_mesas=2, n_casillas=2,
                 n_candidatos=3, prob_mujer=0.5, pasos_por_hora=6,
                 prob_soborno=0.0, prob_acepta_soborno=0.5, candidato_soborno=0,
                 prob_viento=0.0, pasos_viento=None, seed=None):
        super().__init__(rng=seed)
        self.running = True
        self.n_candidatos = n_candidatos
        self.pasos_por_hora = pasos_por_hora
        self.prob_soborno = prob_soborno
        self.prob_acepta_soborno = prob_acepta_soborno
        self.candidato_soborno = min(candidato_soborno, n_candidatos - 1)
        self.prob_viento = prob_viento
        self.pasos_viento = set(pasos_viento or [])   # pasos exactos donde sopla el viento (pruebas)
        self.votos = [0] * n_candidatos
        self.sobornos_ofrecidos = 0
        self.sobornos_aceptados = 0
        self.llegadas_paso = 0

        # Votantes: cada uno nace con edad y con su paso de llegada ya decidido
        for _ in range(n):
            edad = self.random.randint(EDAD_MIN, EDAD_MAX)
            Votante(
                self,
                tiene_ine=self.random.random() < prob_ine,     # independiente de la edad
                preferencia=self.random.randrange(n_candidatos),
                genero=MUJER if self.random.random() < prob_mujer else HOMBRE,
                edad=edad,
                paso_llegada=self.paso_de_llegada(edad),
            )

        self.fila = deque()
        self.mesas = [None] * n_mesas
        self.casillas = [None] * n_casillas
        self.casilla_activa = [True] * n_casillas
        self.votacion_cancelada = False
        self.eventos = []
        self.registro = []

        reportes = {
            "Hora": lambda m: m.hora_actual(),
            "Llegadas": lambda m: m.llegadas_paso,
            "En fila": lambda m: len(m.fila),
            "Ya votaron": lambda m: sum(a.ya_voto for a in m.agents),
            "Rechazados": lambda m: sum(a.estado == RECHAZADO for a in m.agents),
            "Espera promedio": espera_promedio,
            "Edad promedio llegados": edad_promedio_llegados,
            "Mesas ocupadas": lambda m: sum(x is not None for x in m.mesas),
            "Casillas ocupadas": lambda m: sum(x is not None for x in m.casillas),
            "Casillas activas": lambda m: sum(m.casilla_activa),
            "Mujeres que votaron": lambda m: sum(a.ya_voto and a.genero == MUJER for a in m.agents),
            "Hombres que votaron": lambda m: sum(a.ya_voto and a.genero == HOMBRE for a in m.agents),
            "Mujeres rechazadas": lambda m: sum(a.estado == RECHAZADO and a.genero == MUJER for a in m.agents),
            "Hombres rechazados": lambda m: sum(a.estado == RECHAZADO and a.genero == HOMBRE for a in m.agents),
            "Sobornos aceptados": lambda m: m.sobornos_aceptados,
        }
        for i in range(MAX_CANDIDATOS):
            reportes[f"Candidato {i + 1}"] = lambda m, i=i: m.votos[i] if i < len(m.votos) else 0

        self.datacollector = mesa.DataCollector(model_reporters=reportes)
        self.datacollector.collect(self)
        self.snapshot_inicial()

    # ------------------------------------------------------------------
    # Reloj y llegada por edad
    # ------------------------------------------------------------------
    def paso_de_llegada(self, edad):
        """Decide a qué hora llega alguien de esa edad y la convierte en paso."""
        if self.random.random() < prob_tarde(edad):
            hora = self.random.triangular(16, HORA_CIERRE, 17.5)   # sobre todo 5-6 pm
        else:
            hora = self.random.uniform(HORA_APERTURA, 16)          # de 8 am a 4 pm
        return int((hora - HORA_APERTURA) * self.pasos_por_hora)

    def hora_actual(self):
        paso = max(self.steps - 1, 0) if self.steps > 0 else 0
        return HORA_APERTURA + paso / self.pasos_por_hora

    # ------------------------------------------------------------------
    # Registro para Unity
    # ------------------------------------------------------------------
    def registrar(self, tipo, **datos):
        self.eventos.append({"paso": self.steps, "tipo": tipo, **datos})

    def instantanea(self):
        agentes = []
        for a in self.agents:
            if a.estado == LLEGANDO:
                continue
            agentes.append({
                "id": a.unique_id,
                "estado": a.estado,
                "genero": a.genero,
                "edad": a.edad,
                "perfil": a.perfil,
                "tiene_ine": a.tiene_ine,
                "voto": a.voto,
                "comprado": a.comprado_por is not None,
            })
        return agentes

    def snapshot_inicial(self):
        self.registro.append({"paso": 0, "hora": hora_formato(HORA_APERTURA), "agentes": []})

    def cerrar_paso(self):
        self.datacollector.collect(self)
        self.registro.append({
            "paso": self.steps,
            "hora": hora_formato(self.hora_actual()),
            "fila": [a.unique_id for a in self.fila],
            "mesas": [None if x is None else x.unique_id for x in self.mesas],
            "casillas": [None if x is None else x.unique_id for x in self.casillas],
            "casilla_activa": list(self.casilla_activa),
            "agentes": self.instantanea(),
        })

    # ------------------------------------------------------------------
    # Eventos
    # ------------------------------------------------------------------
    def ofrecer_soborno(self, votante):
        if self.random.random() < self.prob_soborno:
            self.sobornos_ofrecidos += 1
            acepta = self.random.random() < self.prob_acepta_soborno
            if acepta:
                votante.comprado_por = self.candidato_soborno
                self.sobornos_aceptados += 1
            self.registrar("soborno", votante=votante.unique_id,
                           candidato=self.candidato_soborno, acepta=acepta)

    def viento(self):
        """Con prob_viento: si hay >1 casilla activa se vuela una; si solo queda una, se cancela."""
        forzado = (self.steps - 1) in self.pasos_viento
        if not forzado and self.random.random() >= self.prob_viento:
            return
        activas = [i for i, ok in enumerate(self.casilla_activa) if ok]
        if len(activas) <= 1:
            self.votacion_cancelada = True
            self.running = False
            self.registrar("viento_cancela")
            return
        i = self.random.choice(activas)
        self.casilla_activa[i] = False
        votante = self.casillas[i]
        if votante is not None:
            # quien estaba votando regresa al inicio de la fila a repetir el proceso
            votante.estado = EN_FILA
            votante.turnos_restantes = 0
            self.casillas[i] = None
            self.fila.appendleft(votante)
        self.registrar("viento_casilla", casilla=i)

    # ------------------------------------------------------------------
    # Paso de simulación
    # ------------------------------------------------------------------
    def step(self):
        t = self.steps - 1          # paso actual (empieza en 0); Mesa suma 1 antes de llamar a step
        self.llegadas_paso = 0

        # 0. VIENTO
        self.viento()
        if self.votacion_cancelada:
            self.cerrar_paso()
            return

        # 1. LLEGADA: llega quien tenga programado este paso
        for v in self.agents:
            if v.estado == LLEGANDO and v.paso_llegada <= t:
                v.estado = EN_FILA
                v.llego_en = self.steps
                self.llegadas_paso += 1
                self.ofrecer_soborno(v)
                if v.perfil == ADULTO_MAYOR:
                    # pasa delante del primer no-mayor de la fila
                    pos = next((k for k, p in enumerate(self.fila) if p.perfil != ADULTO_MAYOR),
                               len(self.fila))
                    self.fila.insert(pos, v)
                else:
                    self.fila.append(v)

        # 2. CASILLAS (solo activas)
        for i, votante in enumerate(self.casillas):
            if votante is not None:
                votante.turnos_restantes -= 1
                if votante.turnos_restantes == 0:
                    votante.estado = YA_VOTO
                    votante.ya_voto = True
                    votante.voto = (votante.comprado_por if votante.comprado_por is not None
                                    else votante.preferencia)
                    self.votos[votante.voto] += 1
                    self.casillas[i] = None

        # 3. MESAS DE INE
        for i, persona in enumerate(self.mesas):
            if persona is None:
                continue
            if persona.turnos_restantes > 0:
                persona.turnos_restantes -= 1
            if persona.turnos_restantes == 0:
                if not persona.tiene_ine:
                    persona.estado = RECHAZADO
                    self.mesas[i] = None
                else:
                    libres = [j for j, c in enumerate(self.casillas)
                              if c is None and self.casilla_activa[j]]
                    if libres:
                        j = libres[0]
                        persona.estado = VOTANDO
                        persona.turnos_restantes = persona.turnos_votar
                        self.casillas[j] = persona
                        self.mesas[i] = None

        # 4. ATENCIÓN: mesas libres reciben al primero de la fila
        for i in range(len(self.mesas)):
            if self.mesas[i] is None and self.fila:
                persona = self.fila.popleft()
                persona.estado = EN_REVISION
                persona.turnos_restantes = TURNOS_REVISION
                if persona.entro_mesa_en is None:
                    persona.entro_mesa_en = self.steps
                self.mesas[i] = persona

        # 5. ¿TERMINÓ? Ya llegaron todos y todos los que tienen INE ya votaron
        todos_llegaron = all(a.estado != LLEGANDO for a in self.agents)
        con_ine = [a for a in self.agents if a.tiene_ine]
        if todos_llegaron and all(a.ya_voto for a in con_ine):
            self.running = False

        self.cerrar_paso()


if __name__ == "__main__":
    modelo = Votacion(n=60, prob_ine=0.85, seed=1)
    while modelo.running and modelo.steps < 1000:
        modelo.step()
    df = modelo.datacollector.get_model_vars_dataframe()
    print("Pasos:", modelo.steps, "| Hora final:", hora_formato(modelo.hora_actual()))
    print("Fila máx:", df["En fila"].max(), "| Espera prom:", round(df["Espera promedio"].iloc[-1], 2))
    print("Votos:", modelo.votos)