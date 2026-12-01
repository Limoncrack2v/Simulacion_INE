using System.Collections.Generic;

// Estas clases tienen EXACTAMENTE los mismos nombres que las llaves del registro.json

public class AgenteDato
{
    public int id;
    public string estado;      // en_fila, en_revision, votando, ya_voto, rechazado
    public string genero;
    public int edad;
    public string perfil;      // normal, adulto_mayor
    public bool tiene_ine;
    public int? voto;          // null si todavía no vota
    public bool comprado;      // aceptó soborno
}

public class PasoDato
{
    public int paso;
    public string hora;                  // "17:30"
    public List<int> fila;               // ids en orden (null en el paso 0)
    public List<int?> mesas;             // id o null por mesa
    public List<int?> casillas;          // id o null por casilla
    public List<bool> casilla_activa;
    public List<AgenteDato> agentes;
}

public class ConfigDato
{
    public int n_mesas;
    public int n_casillas;
    public int n_candidatos;
    public int pasos_por_hora;
    public bool cancelada;
}

public class EventoDato
{
    public int paso;
    public string tipo;        // soborno, viento_casilla, viento_cancela
    public int? casilla;
    public int? votante;
    public int? candidato;
    public bool? acepta;
}

public class RegistroDato
{
    public ConfigDato config;
    public List<PasoDato> pasos;
    public List<EventoDato> eventos;
}
