using System.Collections;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Unity.AI.Navigation;
using UnityEngine;

public class Reproductor : MonoBehaviour
{
    [Header("Modelos (arrastra el modelo desde Project)")]
    public GameObject modeloHombre;
    public GameObject modeloMujer;

    [Header("Escenario (tus modelos de Blender; si están vacíos se usan cubos)")]
    public GameObject modeloMesa;
    public Vector3 rotacionMesa = Vector3.zero;       // grados; ajusta Y si la mesa sale de lado o al revés
    public Vector3 desplazamientoMesa = Vector3.zero; // mueve la mesa respecto al lugar del votante
    public GameObject modeloCasilla;
    public Vector3 rotacionCasilla = new Vector3(0f, 90f, 0f);   // grados; ajusta Y si sale de lado o al revés
    public Vector3 desplazamientoCasilla = Vector3.zero;
    public float espaciadoMesas = 3.5f;               // metros entre una mesa y la siguiente
    public float espaciadoCasillas = 3.5f;            // metros entre una casilla y la siguiente

    [Header("Urna")]
    public GameObject modeloUrna;
    public Vector3 rotacionUrna = Vector3.zero;
    public float escalaUrna = 0.75f;            // 1 = tamaño original; menor = más pequeña
    public Vector3 posicionUrnaRelativa = new Vector3(1.9f, 0f, 0f);  // respecto al lugar del votante (X positivo = detrás de la casilla)
    public Vector3 posicionDeposito = new Vector3(0f, 0f, 0.95f);      // dónde se para el votante, respecto a la urna
    public bool llenadoAutomatico = true;       // ajusta el grosor de cada hoja para que la urna se llene visiblemente
    public float grosorBoleta = 0.004f;         // grosor por hoja (m) si el llenado automático está apagado
    public float alturaInteriorUrna = 0.45f;    // alto del interior de la urna (m)
    public float alturaFondoUrna = 0.71f;       // altura (m) del fondo interior de la urna
    public float alturaRanura = 1.235f;         // altura (m) de la ranura

    [Header("Viento")]
    public Vector3 direccionViento = new Vector3(1f, 0f, 0.4f);   // hacia dónde se lo lleva
    public float duracionVuelo = 3f;                              // segundos antes de que desaparezca

    [Header("Soborno")]
    public Vector3 posEntrada = new Vector3(-15f, 0f, 2.5f);       // donde aparecen los votantes al llegar
    public Vector3 posSobornador = new Vector3(-13.3f, 0f, 4.2f);  // donde espera el que reparte dinero

    [Header("Cámara en primera persona")]
    public float alturaOjos = 1.6f;      // metros
    public float campoVisionPOV = 70f;   // grados

    [Header("Animaciones (clips 'in place' de cada versión)")]
    public AnimationClip idleHombre;
    public AnimationClip caminarHombre;
    public AnimationClip idleMujer;
    public AnimationClip caminarMujer;

    [Header("Simulación")]
    public float segundosPorPaso = 2.5f;
    public float velocidadCaminar = 2f;       // m/s de una persona normal
    public float factorAdultoMayor = 0.6f;    // los mayores caminan más lento
    public bool pausa = false;

    RegistroDato reg;
    int pasoActual = 0;
    float timer = 0f;

    Dictionary<int, Persona> personas = new Dictionary<int, Persona>();
    List<GameObject> casillasObj = new List<GameObject>();
    List<Renderer[]> casillasRend = new List<Renderer[]>();
    List<Color[]> casillasColorOriginal = new List<Color[]>();

    Persona sobornador;

    // Boletas y urnas
    Dictionary<int, string> estadoPrevio = new Dictionary<int, string>();
    Dictionary<int, int> ultimaCasilla = new Dictionary<int, int>();
    float grosorActual;
    // Viento
    GameObject[] urnasObj;
    List<GameObject>[] hojasPorUrna;
    bool[] volada;                      // casillas que ya se llevó el viento
    bool dispersado = false;
    int[] pila;                                                   // boletas dentro de cada urna

    // Selección y cámara en primera persona (POV)
    Dictionary<int, AgenteDato> datosActuales = new Dictionary<int, AgenteDato>();
    Persona seleccionada;
    bool modoPOV = false;
    Vector3 camPosOriginal;
    Quaternion camRotOriginal;
    float camFovOriginal, camNearOriginal;
    HashSet<int> retenidos = new HashSet<int>();                                   // votantes esperando a que les den dinero
    Dictionary<int, (Vector3 destino, Vector3 mira)> pendiente = new Dictionary<int, (Vector3, Vector3)>();

    static readonly Color[] coloresCandidato =
    {
        new Color(0.2f, 0.4f, 1f), new Color(1f, 0.6f, 0.1f), new Color(0.2f, 0.8f, 0.3f),
        new Color(0.9f, 0.2f, 0.2f), new Color(0.7f, 0.3f, 0.9f)
    };

    // ---------- Posiciones donde se PARAN las personas (X = derecha, Z = hacia el fondo) ----------
    float ZEnLinea(int i, int total, float espaciado) { return (i - (total - 1) / 2f) * espaciado; }
    Vector3 PosMesa(int i)    { return new Vector3(-1.3f, 0f, ZEnLinea(i, reg.config.n_mesas, espaciadoMesas)); }
    Vector3 PosCasilla(int i) { return new Vector3(2.7f, 0f, ZEnLinea(i, reg.config.n_casillas, espaciadoCasillas)); }
    Vector3 PosFila(int k)    { return new Vector3(-3.2f - (k % 12) * 0.9f, 0f, -(k / 12) * 0.9f); }
    Vector3 PosVoto(int k)    { return new Vector3(7f + (k % 8) * 0.9f, 0f, 6f - (k / 8) * 0.9f); }
    Vector3 PosRechazo(int k) { return new Vector3(-12f + (k % 10) * 0.9f, 0f, -6f - (k / 10) * 0.9f); }

    void Start()
    {
        string ruta = Path.Combine(Application.streamingAssetsPath, "registro.json");
        if (!File.Exists(ruta)) { Debug.LogError("No encuentro " + ruta); enabled = false; return; }
        reg = JsonConvert.DeserializeObject<RegistroDato>(File.ReadAllText(ruta));

        ConfigurarCamara();
        CrearEscenario();
        CrearSobornador();
        AplicarPaso(0);
    }

    void ConfigurarCamara()
    {
        Camera cam = Camera.main;
        cam.orthographic = false;
        cam.fieldOfView = 50f;
        cam.transform.position = new Vector3(0f, 16f, -17f);
        cam.transform.LookAt(new Vector3(-1f, 0f, 0f));
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.55f, 0.75f, 0.95f);
    }

    GameObject Bloque(string nombre, Vector3 pos, Vector3 escala, Color c)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = nombre;
        g.transform.position = pos;
        g.transform.localScale = escala;
        g.GetComponent<Renderer>().material.color = c;
        return g;
    }

    void CrearEscenario()
    {
        // Piso
        var piso = GameObject.CreatePrimitive(PrimitiveType.Plane);
        piso.name = "Piso";
        piso.transform.localScale = new Vector3(5f, 1f, 3f);
        piso.transform.position = new Vector3(-2f, 0f, 0f);
        piso.GetComponent<Renderer>().material.color = new Color(0.45f, 0.5f, 0.45f);

        // Mesas de INE: un escritorio junto al lugar donde se para el votante
        for (int i = 0; i < reg.config.n_mesas; i++)
        {
            Vector3 p = PosMesa(i);
            Vector3 posMesa = new Vector3(p.x, 0f, p.z + 0.9f) + desplazamientoMesa;
            if (modeloMesa != null)
            {
                var m = Instantiate(modeloMesa, posMesa, Quaternion.Euler(rotacionMesa));
                m.name = "Mesa " + i;
            }
            else
            {
                Bloque("Mesa " + i, new Vector3(posMesa.x, 0.45f, posMesa.z), new Vector3(1.4f, 0.9f, 0.8f),
                       new Color(0.25f, 0.45f, 0.9f));
            }
        }
        // Casillas: una mampara detrás del lugar donde se para el votante
        for (int i = 0; i < reg.config.n_casillas; i++)
        {
            Vector3 p = PosCasilla(i);
            GameObject c;
            if (modeloCasilla != null)
            {
                // el origen del modelo es el lugar donde se para el votante
                c = Instantiate(modeloCasilla, p + desplazamientoCasilla, Quaternion.Euler(rotacionCasilla));
                c.name = "Casilla " + i;
            }
            else
            {
                c = Bloque("Casilla " + i, new Vector3(p.x + 0.9f, 0.9f, p.z),
                           new Vector3(0.3f, 1.8f, 1.6f), new Color(0.6f, 0.6f, 0.65f));
            }
            casillasObj.Add(c);
            var rends = c.GetComponentsInChildren<Renderer>();
            casillasRend.Add(rends);
            var originales = new Color[rends.Length];
            for (int k = 0; k < rends.Length; k++) originales[k] = rends[k].material.color;
            casillasColorOriginal.Add(originales);
        }
    
        // Una urna junto a cada casilla
        pila = new int[reg.config.n_casillas];
        urnasObj = new GameObject[reg.config.n_casillas];
        volada = new bool[reg.config.n_casillas];
        hojasPorUrna = new List<GameObject>[reg.config.n_casillas];
        for (int i = 0; i < hojasPorUrna.Length; i++) hojasPorUrna[i] = new List<GameObject>();
        grosorActual = grosorBoleta;
        if (llenadoAutomatico)
        {
            // votos esperados por urna = votantes con INE entre el número de casillas;
            // la pila llega a ~70% del interior al final (queda margen si una casilla recibe más)
            var ultimo = reg.pasos[reg.pasos.Count - 1];
            int conIne = 0;
            foreach (var a in ultimo.agentes) if (a.tiene_ine) conIne++;
            float porUrna = Mathf.Max(1f, conIne / (float)reg.config.n_casillas);
            grosorActual = Mathf.Clamp(0.7f * alturaInteriorUrna / porUrna, 0.002f, 0.03f);
        }
        if (modeloUrna != null)
        {
            for (int i = 0; i < reg.config.n_casillas; i++)
            {
                var u = Instantiate(modeloUrna, PosUrna(i), Quaternion.Euler(rotacionUrna));
                u.name = "Urna " + i;
                u.transform.localScale = Vector3.one * escalaUrna;
                urnasObj[i] = u;
            }
        }

        // Hornear el NavMesh con el piso y todo lo que acabamos de crear (mesas, casillas)
        var surface = piso.AddComponent<NavMeshSurface>();
        surface.BuildNavMesh();
    }

    void Update()
    {
        if (reg == null || pausa) return;
        timer += Time.deltaTime;
        if (timer >= segundosPorPaso)
        {
            timer = 0f;
            if (pasoActual < reg.pasos.Count - 1)
            {
                pasoActual++;
                AplicarPaso(pasoActual);
                if (pasoActual == reg.pasos.Count - 1 && reg.config.cancelada) StartCoroutine(Dispersar());
            }
        }
    }

    // El que reparte dinero: solo aparece si en el registro hay al menos un soborno
    void CrearSobornador()
    {
        if (modeloHombre == null || !reg.eventos.Exists(e => e.tipo == "soborno")) return;

        var go = Instantiate(modeloHombre, posSobornador, Quaternion.identity);
        go.name = "Sobornador";
        go.transform.localScale = Vector3.one * 1.03f;

        sobornador = go.AddComponent<Persona>();
        sobornador.Iniciar(idleHombre, caminarHombre, velocidadCaminar);
        sobornador.Teletransportar(posSobornador);

        Vector3 haciaEntrada = posEntrada - posSobornador;
        haciaEntrada.y = 0f;
        sobornador.IrA(posSobornador, haciaEntrada.normalized, 1f);
        sobornador.PonerMarcador(new Color(0.1f, 0.5f, 0.1f));
    }

    IEnumerator Mover(Transform t, Vector3 desde, Vector3 hasta, float dur)
    {
        float s = 0f;
        while (s < dur)
        {
            s += Time.deltaTime;
            float u = Mathf.Clamp01(s / dur);
            t.position = Vector3.Lerp(desde, hasta, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 0.15f;
            yield return null;
        }
        t.position = hasta;
    }

    // El sobornador le extiende un billete al votante que acaba de llegar.
    // Si acepta, se lo queda; si no, el billete regresa. Después el votante se va a la fila.
    IEnumerator AnimarSoborno(int id, bool acepta)
    {
        Persona v = personas[id];
        yield return new WaitForSeconds(0.4f);

        var billete = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(billete.GetComponent<Collider>());
        billete.name = "Billete";
        billete.transform.localScale = new Vector3(0.18f, 0.01f, 0.08f);
        billete.GetComponent<Renderer>().material.color = new Color(0.35f, 0.75f, 0.35f);

        Vector3 manoSobornador = sobornador.transform.position + Vector3.up * 1.1f;
        Vector3 manoVotante = v.transform.position + Vector3.up * 1.1f;
        billete.transform.position = manoSobornador;

        yield return StartCoroutine(Mover(billete.transform, manoSobornador, manoVotante, 0.6f));
        yield return new WaitForSeconds(0.4f);
        if (!acepta)
            yield return StartCoroutine(Mover(billete.transform, manoVotante, manoSobornador, 0.6f));
        Destroy(billete);

        retenidos.Remove(id);
        if (pendiente.TryGetValue(id, out var d)) v.IrA(d.destino, d.mira, segundosPorPaso);
    }

    Persona CrearPersona(AgenteDato a)
    {
        bool mujer = a.genero == "mujer";
        GameObject modelo = mujer ? modeloMujer : modeloHombre;
        if (modelo == null) { Debug.LogError("Falta asignar el modelo en el Reproductor"); return null; }

        var go = Instantiate(modelo, posEntrada, Quaternion.LookRotation(Vector3.right));
        go.name = "Votante " + a.id + (mujer ? " (M)" : " (H)");
        go.transform.localScale = Vector3.one * (0.95f + (a.id * 37 % 11) / 100f);   // estaturas distintas

        var per = go.AddComponent<Persona>();
        per.id = a.id;
        float vel = velocidadCaminar * (a.perfil == "adulto_mayor" ? factorAdultoMayor : 1f);
        per.Iniciar(mujer ? idleMujer : idleHombre, mujer ? caminarMujer : caminarHombre, vel);
        return per;
    }

    void AplicarPaso(int idx)
    {
        PasoDato p = reg.pasos[idx];

        // Casillas deshabilitadas por el viento
        for (int i = 0; i < casillasObj.Count; i++)
        {
            bool activa = p.casilla_activa == null || p.casilla_activa[i];
            if (volada[i] || !activa) continue;   // se la lleva el viento (ver AnimarViento)
            for (int k = 0; k < casillasRend[i].Length; k++)
                casillasRend[i][k].material.color = activa
                    ? casillasColorOriginal[i][k]
                    : Color.Lerp(casillasColorOriginal[i][k], new Color(0.5f, 0.05f, 0.05f), 0.65f);
        }

        var enFila = new Dictionary<int, int>();
        var enMesa = new Dictionary<int, int>();
        var enCasilla = new Dictionary<int, int>();
        if (p.fila != null) for (int k = 0; k < p.fila.Count; k++) enFila[p.fila[k]] = k;
        if (p.mesas != null) for (int i = 0; i < p.mesas.Count; i++) if (p.mesas[i].HasValue) enMesa[p.mesas[i].Value] = i;
        if (p.casillas != null) for (int i = 0; i < p.casillas.Count; i++) if (p.casillas[i].HasValue) enCasilla[p.casillas[i].Value] = i;

        // Sobornos de este paso: esos votantes esperan junto al sobornador antes de irse a la fila
        var sobornosDelPaso = new List<EventoDato>();
        if (sobornador != null)
            foreach (var e in reg.eventos)
                if (e.paso == p.paso && e.tipo == "soborno" && e.votante.HasValue)
                {
                    sobornosDelPaso.Add(e);
                    retenidos.Add(e.votante.Value);
                }

        var depositos = new List<(int id, int casilla)>();
        int nVoto = 0, nRechazo = 0;
        foreach (var a in p.agentes)
        {
            bool esNueva = !personas.ContainsKey(a.id);
            if (esNueva)
            {
                var nueva = CrearPersona(a);
                if (nueva == null) { enabled = false; return; }
                personas[a.id] = nueva;
            }
            Persona per = personas[a.id];
            datosActuales[a.id] = a;
            string previo = estadoPrevio.ContainsKey(a.id) ? estadoPrevio[a.id] : null;

            Vector3 destino;
            Vector3 mira = Vector3.right;      // hacia dónde mira al llegar
            Color color = Color.white;
            switch (a.estado)
            {
                case "en_fila":
                    destino = PosFila(enFila.ContainsKey(a.id) ? enFila[a.id] : 0);
                    color = a.comprado ? new Color(0.9f, 0.3f, 0.8f) : Color.white;
                    break;
                case "en_revision":
                    destino = enMesa.ContainsKey(a.id) ? PosMesa(enMesa[a.id]) : PosFila(0);
                    mira = Vector3.forward;          // mira el escritorio
                    color = Color.yellow;
                    break;
                case "votando":
                    destino = enCasilla.ContainsKey(a.id) ? PosCasilla(enCasilla[a.id]) : PosFila(0);
                    if (enCasilla.ContainsKey(a.id)) ultimaCasilla[a.id] = enCasilla[a.id];
                    per.TomarBoleta();                 // lleva la boleta a la casilla
                    color = Color.cyan;
                    break;
                case "ya_voto":
                    int slot = nVoto++;
                    destino = PosVoto(slot);
                    if (previo == "votando" && modeloUrna != null && ultimaCasilla.ContainsKey(a.id))
                    {
                        // acaba de votar: primero pasa a la urna
                        destino = PosDeposito(ultimaCasilla[a.id]);
                        Vector3 haciaUrna = -posicionDeposito;     // mira hacia la urna
                        haciaUrna.y = 0f;
                        mira = haciaUrna.normalized;
                        depositos.Add((a.id, ultimaCasilla[a.id]));
                    }
                    color = a.voto.HasValue ? coloresCandidato[a.voto.Value % coloresCandidato.Length] : Color.green;
                    break;
                default: // rechazado
                    destino = PosRechazo(nRechazo++);
                    mira = Vector3.left;
                    color = Color.red;
                    break;
            }
            if (esNueva) per.Teletransportar(posEntrada + new Vector3(0f, 0f, ((a.id % 5) - 2) * 0.4f));   // aparece en la entrada

            if (retenidos.Contains(a.id))
            {
                pendiente[a.id] = (destino, mira);     // espera a que termine el soborno
                if (esNueva)
                {
                    Vector3 h = posSobornador - per.transform.position;
                    h.y = 0f;
                    per.IrA(per.transform.position, h.normalized, segundosPorPaso);   // se queda mirando al sobornador
                }
            }
            else
            {
                per.IrA(destino, mira, segundosPorPaso);
            }
            per.PonerMarcador(color);
            estadoPrevio[a.id] = a.estado;
        }

        foreach (var e in sobornosDelPaso)
            if (personas.ContainsKey(e.votante.Value))
                StartCoroutine(AnimarSoborno(e.votante.Value, e.acepta == true));

        foreach (var d in depositos)
            StartCoroutine(DepositarBoleta(d.id, d.casilla));

        // Eventos de viento de este paso
        foreach (var e in reg.eventos)
        {
            if (e.paso != p.paso) continue;
            if (e.tipo == "viento_casilla" && e.casilla.HasValue) AnimarViento(e.casilla.Value);
            else if (e.tipo == "viento_cancela")
                for (int i = 0; i < volada.Length; i++) AnimarViento(i);
        }
    }

    // ================= Viento =================
    // Lanza los objetos por el aire (hacia direccionViento), girando, y los borra al terminar.
    IEnumerator Volar(List<Transform> objetos)
    {
        Vector3 dir = direccionViento.normalized;
        var vel = new Vector3[objetos.Count];
        var giro = new Vector3[objetos.Count];
        for (int i = 0; i < objetos.Count; i++)
        {
            vel[i] = dir * Random.Range(4f, 8f) + Vector3.up * Random.Range(2f, 5f);
            giro[i] = Random.onUnitSphere * Random.Range(120f, 420f);
        }

        float t = 0f;
        while (t < duracionVuelo)
        {
            float dt = Time.deltaTime;
            t += dt;
            for (int i = 0; i < objetos.Count; i++)
            {
                if (objetos[i] == null) continue;
                objetos[i].position += vel[i] * dt;
                vel[i] += Vector3.up * 0.8f * dt;               // sube un poco más
                objetos[i].Rotate(giro[i] * dt, Space.World);
            }
            yield return null;
        }
        foreach (var o in objetos) if (o != null) Destroy(o.gameObject);
    }

    // El viento se lleva una casilla junto con su urna y las boletas que tenía adentro.
    void AnimarViento(int casilla)
    {
        if (casilla < 0 || casilla >= volada.Length || volada[casilla]) return;
        volada[casilla] = true;

        var lista = new List<Transform>();
        if (casillasObj[casilla] != null) lista.Add(casillasObj[casilla].transform);
        if (urnasObj[casilla] != null) lista.Add(urnasObj[casilla].transform);
        foreach (var h in hojasPorUrna[casilla]) if (h != null) lista.Add(h.transform);
        StartCoroutine(Volar(lista));
    }

    // Votación cancelada: los que no alcanzaron a votar se van del lugar.
    IEnumerator Dispersar()
    {
        if (dispersado) yield break;
        dispersado = true;
        yield return new WaitForSeconds(2.5f);            // tiempo para que vuele todo
        foreach (var par in personas)
        {
            if (!datosActuales.ContainsKey(par.Key)) continue;
            string estado = datosActuales[par.Key].estado;
            if (estado == "ya_voto" || estado == "rechazado") continue;
            par.Value.IrA(new Vector3(-24f, 0f, Random.Range(-6f, 6f)), Vector3.left, 6f);
        }
    }

    // ================= Urna y boletas =================
    Vector3 PosUrna(int i)     { return PosCasilla(i) + posicionUrnaRelativa; }
    Vector3 PosDeposito(int i) { return PosUrna(i) + posicionDeposito; }

    IEnumerator MoverRecto(Transform t, Vector3 desde, Vector3 hasta, float dur)
    {
        float s = 0f;
        while (s < dur)
        {
            s += Time.deltaTime;
            t.position = Vector3.Lerp(desde, hasta, Mathf.Clamp01(s / dur));
            yield return null;
        }
        t.position = hasta;
    }

    // El votante llega a la urna, la hoja sube sobre la ranura, cae adentro y se suma a la pila.
    IEnumerator DepositarBoleta(int id, int casilla)
    {
        Persona v = personas[id];

        // esperar (máx. 5 s) a que llegue frente a la urna
        Vector3 meta = PosDeposito(casilla);
        float espera = 0f;
        while (espera < 5f)
        {
            Vector3 d = v.transform.position - meta;
            d.y = 0f;
            if (d.magnitude < 0.35f) break;
            espera += Time.deltaTime;
            yield return null;
        }

        GameObject b = v.SoltarBoleta();
        if (b == null) yield break;
        if (volada[casilla])                       // la urna ya se la llevó el viento: la hoja sale volando
        {
            StartCoroutine(Volar(new List<Transform> { b.transform }));
            yield break;
        }

        // 1) subir y ponerse de canto sobre la ranura
        Vector3 ini = b.transform.position;
        Quaternion rotIni = b.transform.rotation;
        Vector3 arriba = PosUrna(casilla) + Vector3.up * (alturaRanura * escalaUrna + 0.2f);
        Vector3 escIni = b.transform.localScale;
        float t = 0f;
        while (t < 0.6f)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / 0.6f);
            b.transform.position = Vector3.Lerp(ini, arriba, u);
            b.transform.rotation = Quaternion.Slerp(rotIni, Quaternion.identity, u);
            b.transform.localScale = Vector3.Lerp(escIni, escIni * escalaUrna, u);   // se achica para caber en la ranura
            yield return null;
        }

        // 2) caer por la ranura hasta la pila
        float alturaPila = (alturaFondoUrna + pila[casilla] * grosorActual) * escalaUrna;
        Vector3 abajo = PosUrna(casilla) + Vector3.up * (alturaPila + 0.14f);
        yield return StartCoroutine(MoverRecto(b.transform, arriba, abajo, 0.5f));
        if (volada[casilla]) { Destroy(b); yield break; }     // el viento llegó a media caída
        Destroy(b);

        // 3) queda una hoja acostada en la pila
        pila[casilla]++;
        var hoja = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(hoja.GetComponent<Collider>());
        hoja.name = "Boleta depositada";
        hoja.transform.localScale = new Vector3(0.2f, Mathf.Max(0.003f, grosorActual * 0.9f), 0.26f) * escalaUrna;
        hoja.transform.position = PosUrna(casilla) + new Vector3(Random.Range(-0.06f, 0.06f) * escalaUrna,
                                                                  Mathf.Min(alturaPila, (alturaFondoUrna + alturaInteriorUrna) * escalaUrna),
                                                                  Random.Range(-0.06f, 0.06f) * escalaUrna);
        hoja.transform.rotation = Quaternion.Euler(0f, Random.Range(-35f, 35f), 0f);
        hoja.GetComponent<Renderer>().material.color = new Color(0.97f, 0.97f, 0.92f);
        hojasPorUrna[casilla].Add(hoja);
    }

    // ================= Selección y POV =================
    Rect PanelHud() { return new Rect(10, 10, 260, 150 + 20 * reg.config.n_candidatos); }
    Rect PanelAgente() { return new Rect(Screen.width - 300, 10, 290, 280); }

    void Seleccionar(Persona nueva)
    {
        if (seleccionada != null) seleccionada.PonerSeleccion(false);
        seleccionada = nueva;
        if (seleccionada != null) seleccionada.PonerSeleccion(true);
    }

    void MostrarModelo(Persona p, bool visible)
    {
        foreach (var rend in p.GetComponentsInChildren<Renderer>()) rend.enabled = visible;
    }

    void EntrarPOV()
    {
        if (seleccionada == null || modoPOV) return;
        Camera cam = Camera.main;
        camPosOriginal = cam.transform.position;
        camRotOriginal = cam.transform.rotation;
        camFovOriginal = cam.fieldOfView;
        camNearOriginal = cam.nearClipPlane;

        MostrarModelo(seleccionada, false);   // para no ver el interior de su propia cabeza
        cam.fieldOfView = campoVisionPOV;
        cam.nearClipPlane = 0.05f;
        modoPOV = true;
        PonerCamaraEnOjos(seleccionada, true);
    }

    void SalirPOV()
    {
        if (!modoPOV) return;
        Camera cam = Camera.main;
        if (seleccionada != null) MostrarModelo(seleccionada, true);
        cam.transform.position = camPosOriginal;
        cam.transform.rotation = camRotOriginal;
        cam.fieldOfView = camFovOriginal;
        cam.nearClipPlane = camNearOriginal;
        modoPOV = false;
    }

    // Pasa al votante anterior (-1) o siguiente (+1), por número de id
    void CambiarPOV(int direccion)
    {
        var ids = new List<int>(personas.Keys);
        if (ids.Count == 0) return;
        ids.Sort();
        int i = seleccionada != null ? ids.IndexOf(seleccionada.id) : 0;
        i = (i + direccion + ids.Count) % ids.Count;

        if (modoPOV && seleccionada != null) MostrarModelo(seleccionada, true);
        Seleccionar(personas[ids[i]]);
        if (modoPOV) MostrarModelo(seleccionada, false);
    }

    void PonerCamaraEnOjos(Persona p, bool instantaneo)
    {
        Camera cam = Camera.main;
        Vector3 ojos = p.transform.position
                       + Vector3.up * alturaOjos * p.transform.localScale.y
                       + p.transform.forward * 0.12f;
        cam.transform.position = ojos;
        cam.transform.rotation = instantaneo
            ? p.transform.rotation
            : Quaternion.Slerp(cam.transform.rotation, p.transform.rotation, 8f * Time.deltaTime);
    }

    void LateUpdate()
    {
        if (modoPOV && seleccionada != null) PonerCamaraEnOjos(seleccionada, false);
    }

    void ManejarEntrada()
    {
        Event e = Event.current;

        // Esc: salir del POV; si no estás en POV, deseleccionar
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
        {
            if (modoPOV) SalirPOV(); else Seleccionar(null);
            e.Use();
            return;
        }

        // Clic izquierdo sobre una persona (no estando en POV ni sobre los paneles)
        if (e.type == EventType.MouseDown && e.button == 0 && !modoPOV)
        {
            if (PanelHud().Contains(e.mousePosition)) return;
            if (seleccionada != null && PanelAgente().Contains(e.mousePosition)) return;

            Vector3 pantalla = new Vector3(e.mousePosition.x, Screen.height - e.mousePosition.y, 0f);
            Ray rayo = Camera.main.ScreenPointToRay(pantalla);
            if (Physics.Raycast(rayo, out RaycastHit golpe, 200f, ~0, QueryTriggerInteraction.Collide))
            {
                Persona p = golpe.collider.GetComponentInParent<Persona>();
                if (p != null && personas.ContainsKey(p.id)) { Seleccionar(p); return; }
            }
            Seleccionar(null);
        }
    }

    void DibujarPanelAgente()
    {
        if (seleccionada == null || !datosActuales.ContainsKey(seleccionada.id)) return;
        AgenteDato a = datosActuales[seleccionada.id];
        Rect panel = PanelAgente();

        GUI.Box(panel, "");
        GUILayout.BeginArea(new Rect(panel.x + 10, panel.y + 8, panel.width - 20, panel.height - 16));
        GUILayout.Label("Votante " + a.id + "  (" + a.genero + ", " + a.edad + " años)");
        GUILayout.Label("Perfil: " + (a.perfil == "adulto_mayor" ? "adulto mayor" : "normal"));
        GUILayout.Label("INE: " + (a.tiene_ine ? "sí" : "NO"));
        GUILayout.Label("Estado: " + a.estado);
        if (a.comprado) GUILayout.Label("Aceptó soborno");
        if (a.voto.HasValue) GUILayout.Label("Votó por: candidato " + (a.voto.Value + 1));

        if (!modoPOV)
        {
            if (GUILayout.Button("Ver desde su cámara")) EntrarPOV();
            if (GUILayout.Button("Deseleccionar")) Seleccionar(null);
        }
        else
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("< Anterior")) CambiarPOV(-1);
            if (GUILayout.Button("Siguiente >")) CambiarPOV(1);
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Salir de POV (Esc)")) SalirPOV();
        }
        GUILayout.EndArea();
    }

    void OnGUI()
    {
        if (reg == null) return;
        ManejarEntrada();
        PasoDato p = reg.pasos[pasoActual];

        int enFila = p.fila != null ? p.fila.Count : 0;
        int votaron = 0, rechazados = 0;
        var porCandidato = new int[reg.config.n_candidatos];
        foreach (var a in p.agentes)
        {
            if (a.estado == "ya_voto") { votaron++; if (a.voto.HasValue) porCandidato[a.voto.Value]++; }
            if (a.estado == "rechazado") rechazados++;
        }

        GUI.Box(new Rect(10, 10, 260, 150 + 20 * porCandidato.Length), "");
        GUILayout.BeginArea(new Rect(20, 15, 240, 400));
        GUILayout.Label("Hora: " + p.hora + "   (paso " + p.paso + ")");
        GUILayout.Label("En fila: " + enFila);
        GUILayout.Label("Ya votaron: " + votaron + "   Rechazados: " + rechazados);
        for (int i = 0; i < porCandidato.Length; i++)
            GUILayout.Label("Candidato " + (i + 1) + ": " + porCandidato[i]);
        if (GUILayout.Button(pausa ? "Continuar" : "Pausa")) pausa = !pausa;
        GUILayout.Label("Segundos por paso: " + segundosPorPaso.ToString("0.00"));
        segundosPorPaso = GUILayout.HorizontalSlider(segundosPorPaso, 0.5f, 5f);
        GUILayout.EndArea();

        string msg = "";
        foreach (var e in reg.eventos)
        {
            if (e.paso != p.paso) continue;
            if (e.tipo == "viento_casilla") msg += "¡Viento! Se voló la casilla " + e.casilla + "\n";
            else if (e.tipo == "viento_cancela") msg += "¡Viento! Votación CANCELADA\n";
            else if (e.tipo == "soborno") msg += "Soborno al votante " + e.votante + (e.acepta == true ? " (aceptó)" : " (rechazó)") + "\n";
        }
        if (msg != "") GUI.Label(new Rect(Screen.width / 2 - 160, 10, 400, 80), msg);

        if (reg.config.cancelada && pasoActual == reg.pasos.Count - 1)
        {
            var estilo = new GUIStyle(GUI.skin.label) { fontSize = 36, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            estilo.normal.textColor = Color.red;
            GUI.Label(new Rect(0, Screen.height / 2 - 60, Screen.width, 120), "VOTACIÓN CANCELADA POR VIENTO", estilo);
        }

        DibujarPanelAgente();
    }
}
