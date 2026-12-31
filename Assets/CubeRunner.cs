using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

// CUBE RUNNER
// Colocar este script num GameObject vazio e carregar em Play.
// O jogador, a pista, os obstáculos e as moedas são criados por código.
public class CubeRunner : MonoBehaviour
{
    [Header("Movimento")]
    public float velocidadeInicial = 12f;
    public float velocidadeMaxima = 25f;
    public float aceleracao = 0.3f;        // aumento de velocidade por segundo
    public float velocidadeLateral = 10f;

    [Header("Pista")]
    public float larguraPista = 8f;
    public float distanciaEntreFilas = 16f;

    [Header("Pontuação")]
    public int pontosPorMoeda = 10;

    [Header("Som")]
    [Range(0f, 1f)] public float volume = 0.5f;

    [Header("Cores")]
    public Color corJogador = Color.red;
    public Color corPista = Color.gray;
    public Color corObstaculo = new Color(0.15f, 0.2f, 0.35f);
    public Color corMoeda = new Color(1f, 0.8f, 0.1f);

    enum Estado { Inicio, AJogar, GameOver }
    Estado estado = Estado.Inicio;

    Rigidbody jogador;
    Transform pista;
    Transform camara;
    readonly List<GameObject> objetos = new List<GameObject>();
    readonly float[] faixas = { -2.5f, 0f, 2.5f };

    AudioSource fonteSom;
    AudioClip somMoeda;
    AudioClip somGameOver;

    float velocidade;
    float proximaFila;
    int moedas;
    int recorde;

    int Pontuacao
    {
        get { return Mathf.Max(0, Mathf.FloorToInt(jogador.position.z)) + moedas * pontosPorMoeda; }
    }

    void Start()
    {
        recorde = PlayerPrefs.GetInt("Recorde", 0);
        CriarPista();
        CriarJogador();
        PrepararCamara();
        PrepararSons();
        Reiniciar();
        estado = Estado.Inicio;
    }

    // ---------- Criação dos objetos ----------

    GameObject CriarObjeto(PrimitiveType tipo, string nome, Vector3 posicao, Vector3 escala, Color cor)
    {
        GameObject obj = GameObject.CreatePrimitive(tipo);
        obj.name = nome;
        obj.transform.position = posicao;
        obj.transform.localScale = escala;
        obj.GetComponent<Renderer>().material.color = cor;
        return obj;
    }

    void CriarPista()
    {
        pista = CriarObjeto(PrimitiveType.Cube, "Pista", new Vector3(0f, -0.5f, 80f),
                            new Vector3(larguraPista, 1f, 240f), corPista).transform;
    }

    void CriarJogador()
    {
        GameObject cubo = CriarObjeto(PrimitiveType.Cube, "Jogador", new Vector3(0f, 0.5f, 0f),
                                      Vector3.one, corJogador);
        jogador = cubo.AddComponent<Rigidbody>();
        jogador.mass = 1f;
        jogador.useGravity = true;
        jogador.interpolation = RigidbodyInterpolation.Interpolate;
        jogador.collisionDetectionMode = CollisionDetectionMode.Continuous;
        jogador.constraints = RigidbodyConstraints.FreezeRotation;
        cubo.AddComponent<DetetorColisoes>().jogo = this;
    }

    void PrepararCamara()
    {
        if (Camera.main != null)
        {
            camara = Camera.main.transform;
        }
        else
        {
            GameObject nova = new GameObject("Camara");
            nova.AddComponent<Camera>();
            nova.AddComponent<AudioListener>();
            camara = nova.transform;
        }
    }

    // Os sons são gerados por código, sem ficheiros de áudio
    void PrepararSons()
    {
        fonteSom = gameObject.AddComponent<AudioSource>();
        fonteSom.playOnAwake = false;
        somMoeda = CriarSom("SomMoeda", 988f, 1319f, 0.25f);      // duas notas a subir
        somGameOver = CriarSom("SomGameOver", 330f, 165f, 0.6f);  // duas notas a descer
    }

    // Primeira nota durante 30% do tempo, depois a segunda, com o volume a descer até zero
    AudioClip CriarSom(string nome, float nota1, float nota2, float duracao)
    {
        const int frequencia = 44100;
        int total = Mathf.CeilToInt(frequencia * duracao);
        float[] amostras = new float[total];
        float fase = 0f;
        for (int i = 0; i < total; i++)
        {
            float progresso = (float)i / total;
            float nota = progresso < 0.3f ? nota1 : nota2;
            fase += 2f * Mathf.PI * nota / frequencia;
            float entrada = Mathf.Min(1f, i / 200f); // evita um estalido no início
            amostras[i] = Mathf.Sin(fase) * (1f - progresso) * entrada * 0.6f;
        }
        AudioClip clip = AudioClip.Create(nome, total, 1, frequencia, false);
        clip.SetData(amostras, 0);
        return clip;
    }

    // Cada fila tem 1 ou 2 faixas bloqueadas e pelo menos uma livre, com uma moeda.
    void CriarFila(float z)
    {
        int faixaLivre = Random.Range(0, faixas.Length);
        int faixaExtraLivre = Random.value < 0.5f ? Random.Range(0, faixas.Length) : faixaLivre;

        for (int i = 0; i < faixas.Length; i++)
        {
            if (i == faixaLivre || i == faixaExtraLivre) continue;
            objetos.Add(CriarObjeto(PrimitiveType.Cube, "Obstaculo",
                new Vector3(faixas[i], 1.25f, z), new Vector3(2.2f, 3.75f, 1f), corObstaculo));
        }

        GameObject moeda = CriarObjeto(PrimitiveType.Cylinder, "Moeda",
            new Vector3(faixas[faixaLivre], 0.8f, z), new Vector3(0.9f, 0.08f, 0.9f), corMoeda);
        moeda.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        moeda.GetComponent<Collider>().isTrigger = true;
        objetos.Add(moeda);
    }

    // ---------- Ciclo do jogo ----------

    void Update()
    {
        if (estado != Estado.AJogar)
        {
            if (TeclaComecar()) Comecar();
            return;
        }

        velocidade = Mathf.Min(velocidade + aceleracao * Time.deltaTime, velocidadeMaxima);

        float z = jogador.position.z;
        while (proximaFila < z + 120f)
        {
            CriarFila(proximaFila);
            proximaFila += distanciaEntreFilas;
        }

        // Roda as moedas e apaga o que já ficou para trás
        for (int i = objetos.Count - 1; i >= 0; i--)
        {
            GameObject obj = objetos[i];
            if (obj == null) { objetos.RemoveAt(i); continue; }
            if (obj.name == "Moeda") obj.transform.Rotate(0f, 180f * Time.deltaTime, 0f, Space.World);
            if (obj.transform.position.z < z - 15f)
            {
                Destroy(obj);
                objetos.RemoveAt(i);
            }
        }

        if (jogador.position.y < -2f) TerminarJogo(); // caiu da pista
    }

    void FixedUpdate()
    {
        if (estado != Estado.AJogar) return;

        // AddForce leva o cubo até à velocidade pretendida, sem mexer na gravidade (eixo Y)
        Vector3 atual = VelocidadeAtual();
        Vector3 diferenca = new Vector3(LerDirecao() * velocidadeLateral - atual.x, 0f, velocidade - atual.z);
        jogador.AddForce(diferenca, ForceMode.VelocityChange);

        // A pista acompanha o jogador, por isso nunca acaba
        pista.position = new Vector3(0f, -0.5f, jogador.position.z + 80f);
    }

    void LateUpdate()
    {
        Vector3 alvo = jogador.transform.position;
        camara.position = new Vector3(alvo.x * 0.5f, 5f, alvo.z - 8f);
        camara.rotation = Quaternion.Euler(20f, 0f, 0f);
    }

    void Comecar()
    {
        Reiniciar();
        estado = Estado.AJogar;
    }

    void Reiniciar()
    {
        foreach (GameObject obj in objetos)
        {
            if (obj != null) Destroy(obj);
        }
        objetos.Clear();

        moedas = 0;
        velocidade = velocidadeInicial;
        proximaFila = 30f;
        jogador.isKinematic = false;
        jogador.position = new Vector3(0f, 0.5f, 0f);
        jogador.transform.position = new Vector3(0f, 0.5f, 0f);
        pista.position = new Vector3(0f, -0.5f, 80f);
    }

    public void ApanharMoeda(GameObject moeda)
    {
        if (estado != Estado.AJogar) return;
        moedas++;
        fonteSom.PlayOneShot(somMoeda, volume);
        objetos.Remove(moeda);
        Destroy(moeda);
    }

    public void TerminarJogo()
    {
        if (estado != Estado.AJogar) return;
        estado = Estado.GameOver;
        fonteSom.PlayOneShot(somGameOver, volume);
        jogador.isKinematic = true; // para o cubo
        if (Pontuacao > recorde)
        {
            recorde = Pontuacao;
            PlayerPrefs.SetInt("Recorde", recorde);
        }
    }

    Vector3 VelocidadeAtual()
    {
#if UNITY_6000_0_OR_NEWER
        return jogador.linearVelocity;
#else
        return jogador.velocity;
#endif
    }

    // ---------- Controlos (funciona com o Input antigo e com o novo) ----------

    float LerDirecao()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        Keyboard t = Keyboard.current;
        if (t == null) return 0f;
        float d = 0f;
        if (t.leftArrowKey.isPressed || t.aKey.isPressed) d -= 1f;
        if (t.rightArrowKey.isPressed || t.dKey.isPressed) d += 1f;
        return d;
#else
        float d = 0f;
        if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A)) d -= 1f;
        if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D)) d += 1f;
        return d;
#endif
    }

    bool TeclaComecar()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        return Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Space);
#endif
    }

    // ---------- Interface ----------

    void OnGUI()
    {
        int tamanho = Mathf.Max(14, Screen.height / 22);
        GUIStyle texto = new GUIStyle(GUI.skin.label);
        texto.fontSize = tamanho;
        texto.normal.textColor = Color.white;

        if (estado == Estado.AJogar)
        {
            GUI.Label(new Rect(20, 15, Screen.width, tamanho * 2),
                      "Pontos: " + Pontuacao + "    Moedas: " + moedas, texto);
            return;
        }

        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        texto.alignment = TextAnchor.MiddleCenter;
        GUIStyle titulo = new GUIStyle(texto);
        titulo.fontSize = tamanho * 2;
        titulo.fontStyle = FontStyle.Bold;
        GUIStyle botao = new GUIStyle(GUI.skin.button);
        botao.fontSize = tamanho;

        bool fim = estado == Estado.GameOver;
        float meio = Screen.height / 2f;

        GUI.Label(new Rect(0, meio - tamanho * 6, Screen.width, tamanho * 3),
                  fim ? "GAME OVER" : "CUBE RUNNER", titulo);
        GUI.Label(new Rect(0, meio - tamanho * 2.5f, Screen.width, tamanho * 2),
                  fim ? "Pontos: " + Pontuacao + "    Recorde: " + recorde
                      : "Setas ou A/D para desviar", texto);

        Rect area = new Rect(Screen.width / 2f - tamanho * 7, meio + tamanho, tamanho * 14, tamanho * 2.5f);
        if (GUI.Button(area, fim ? "Reiniciar (Espaço)" : "Jogar (Espaço)", botao)) Comecar();
    }
}

// Adicionado automaticamente ao cubo do jogador
public class DetetorColisoes : MonoBehaviour
{
    [HideInInspector] public CubeRunner jogo;

    void OnCollisionEnter(Collision colisao)
    {
        if (colisao.gameObject.name == "Obstaculo") jogo.TerminarJogo();
    }

    void OnTriggerEnter(Collider outro)
    {
        if (outro.gameObject.name == "Moeda") jogo.ApanharMoeda(outro.gameObject);
    }
}
