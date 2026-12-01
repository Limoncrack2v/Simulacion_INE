using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Va pegado a cada persona. Usa un NavMeshAgent para caminar por el piso rodeando mesas y
// otras personas, y mezcla las animaciones de idle (parada) y caminar según su velocidad real.
public class Persona : MonoBehaviour
{
    public int id = -1;                     // id del votante en el registro
    public Vector3 mirar = Vector3.right;   // hacia dónde mira cuando está parada

    const float VELOCIDAD_DEL_CLIP = 2f;    // el clip de caminar de este pack va a 2 m/s

    NavMeshAgent agente;
    float velocidadBase = 2f;

    PlayableGraph graph;
    AnimationMixerPlayable mixer;
    AnimationClipPlayable pIdle, pCaminar;
    AnimationClip cIdle, cCaminar;
    float peso = 0f;                        // 0 = idle, 1 = caminando
    bool listo = false;
    Renderer marcador;

    public void Iniciar(AnimationClip idle, AnimationClip caminar, float vel)
    {
        velocidadBase = vel;
        cIdle = idle;
        cCaminar = caminar;

        // Marcador flotante sobre la cabeza (indica el estado: fila, revisión, votó...)
        var m = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(m.GetComponent<Collider>());
        m.transform.SetParent(transform, false);
        m.transform.localPosition = new Vector3(0f, 2.1f, 0f);
        m.transform.localScale = Vector3.one * 0.25f;
        marcador = m.GetComponent<Renderer>();

        // Collider para poder seleccionarla con el mouse (no afecta a la navegación)
        var col = gameObject.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0f, 0.9f, 0f);
        col.radius = 0.35f;
        col.height = 1.8f;
        col.isTrigger = true;

        // Navegación
        agente = gameObject.AddComponent<NavMeshAgent>();
        agente.speed = vel;
        agente.acceleration = 8f;
        agente.angularSpeed = 360f;
        agente.radius = 0.3f;
        agente.height = 1.8f;
        agente.stoppingDistance = 0.05f;
        agente.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
        agente.avoidancePriority = Random.Range(30, 70);   // para que se destraben entre sí

        var anim = GetComponent<Animator>();
        if (anim == null) anim = gameObject.AddComponent<Animator>();
        anim.applyRootMotion = false;       // nosotros movemos a la persona, no la animación

        if (idle == null || caminar == null)
        {
            Debug.LogWarning("Faltan los clips de animación en el Reproductor.");
            return;
        }

        graph = PlayableGraph.Create("Persona " + name);
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        var salida = AnimationPlayableOutput.Create(graph, "anim", anim);
        mixer = AnimationMixerPlayable.Create(graph, 2);
        pIdle = AnimationClipPlayable.Create(graph, idle);
        pCaminar = AnimationClipPlayable.Create(graph, caminar);
        graph.Connect(pIdle, 0, mixer, 0);
        graph.Connect(pCaminar, 0, mixer, 1);
        mixer.SetInputWeight(0, 1f);
        mixer.SetInputWeight(1, 0f);
        salida.SetSourcePlayable(mixer);
        graph.Play();

        // Que no todos estén en el mismo punto de la animación
        pIdle.SetTime(Random.value * idle.length);
        pCaminar.SetTime(Random.value * caminar.length);
        listo = true;
    }

    // Coloca a la persona de golpe en un punto del piso (para cuando aparece).
    public void Teletransportar(Vector3 pos)
    {
        if (NavMesh.SamplePosition(pos, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            agente.Warp(hit.position);
        else
            transform.position = pos;
    }

    // A dónde ir, hacia dónde mirar al llegar y cuánto dura un paso de la simulación.
    // Camina a su velocidad normal; solo acelera (hasta 1.8x) si no alcanzaría a llegar dentro del paso.
    public void IrA(Vector3 destino, Vector3 haciaDondeMira, float segundosPorPaso)
    {
        mirar = haciaDondeMira;

        Vector3 objetivo = destino;
        if (NavMesh.SamplePosition(destino, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
            objetivo = hit.position;

        float dist = Vector3.Distance(transform.position, objetivo);
        float necesaria = dist / (segundosPorPaso * 0.8f);
        agente.speed = Mathf.Clamp(necesaria, velocidadBase, velocidadBase * 1.8f);

        if (agente.isOnNavMesh) agente.SetDestination(objetivo);
    }

    // Agranda la bolita de la cabeza para saber cuál está seleccionada
    // ----- Boleta que lleva en la mano -----
    public GameObject boleta;

    public void TomarBoleta()
    {
        if (boleta != null) return;
        var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(b.GetComponent<Collider>());
        b.name = "Boleta";
        b.transform.SetParent(transform, false);
        b.transform.localPosition = new Vector3(0.12f, 1.1f, 0.3f);   // delante del pecho
        b.transform.localRotation = Quaternion.identity;
        b.transform.localScale = new Vector3(0.22f, 0.28f, 0.004f);   // hoja parada
        b.GetComponent<Renderer>().material.color = new Color(0.97f, 0.97f, 0.92f);
        boleta = b;
    }

    // Suelta la boleta (queda libre en el mundo) y la devuelve
    public GameObject SoltarBoleta()
    {
        var b = boleta;
        boleta = null;
        if (b != null) b.transform.SetParent(null, true);
        return b;
    }

    public void PonerSeleccion(bool seleccionada)
    {
        if (marcador != null) marcador.transform.localScale = Vector3.one * (seleccionada ? 0.45f : 0.25f);
    }

    public void PonerMarcador(Color c)
    {
        if (marcador != null) marcador.material.color = c;
    }

    void Update()
    {
        if (agente == null || !agente.isOnNavMesh) return;

        float v = agente.velocity.magnitude;
        bool camina = v > 0.1f;

        // Parada y ya llegó: girar hacia donde debe mirar
        if (!camina && !agente.pathPending && agente.remainingDistance <= agente.stoppingDistance + 0.15f)
        {
            Quaternion q = Quaternion.LookRotation(mirar);
            transform.rotation = Quaternion.Slerp(transform.rotation, q, 4f * Time.deltaTime);
        }

        if (!listo) return;

        peso = Mathf.MoveTowards(peso, camina ? 1f : 0f, 6f * Time.deltaTime);
        mixer.SetInputWeight(0, 1f - peso);
        mixer.SetInputWeight(1, peso);
        if (camina) pCaminar.SetSpeed(Mathf.Clamp(v / VELOCIDAD_DEL_CLIP, 0.5f, 2f));   // pies sin patinar

        // Repetir las animaciones en bucle
        if (pIdle.GetTime() >= cIdle.length) pIdle.SetTime(pIdle.GetTime() - cIdle.length);
        if (pCaminar.GetTime() >= cCaminar.length) pCaminar.SetTime(pCaminar.GetTime() - cCaminar.length);
    }

    void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }
}
