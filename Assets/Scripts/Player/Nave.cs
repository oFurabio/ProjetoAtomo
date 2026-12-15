using System.Collections;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(SpriteRenderer), typeof(Animator))]
public class Nave : MonoBehaviour {
    [Header("Movimento")]
    [Tooltip("Velocidade da nave em unidades por segundo.")]
    [SerializeField] private float speed = 5f;
    [Tooltip("Distância máxima do centro da tela até a borda horizontal que a nave pode alcançar.")]
    [SerializeField] private float limitX = 8f;
    [Tooltip("Distância máxima do centro da tela até a borda vertical que a nave pode alcançar.")]
    [SerializeField] private float limitY = 4.5f;

    [Header("Áudio")]
    [SerializeField] private AudioSource shootSound;
    [SerializeField] private AudioSource dashSound;
    [SerializeField] private AudioSource coletou;

    [Header("Referências")]
    [Tooltip("Objeto ativado quando a nave morre (efeito ou tela de morte).")]
    public GameObject morte;
    [SerializeField] private GameManager gm;
    [Tooltip("Efeito de fogo do propulsor, escondido na morte.")]
    [SerializeField] private GameObject fogo;
    [Tooltip("Indicador visual do cooldown, escondido na morte.")]
    [SerializeField] private GameObject cooldown;

    [Header("Colisão")]
    [Tooltip("Layer da nave.")]
    [SerializeField] private int camadaNave = 6;
    [Tooltip("Layer dos objetos que causam dano à nave.")]
    [SerializeField] private int camadaPerigo = 7;

    [Header("Vida")]
    [SerializeField] private int vidaInicial = 3;
    [SerializeField] private int vidaMaxima = 10;
    [Tooltip("Duração, em segundos, da invulnerabilidade depois de levar dano.")]
    [SerializeField] private float invulne = 1f;
    public int VidaAtual;
    public static bool dead;

    [Header("Tiro")]
    [Tooltip("Tempo mínimo, em segundos, entre dois tiros.")]
    [SerializeField] private float attackCooldown = 0.3f;
    [SerializeField] private Transform firePoint;
    [Tooltip("Pool de tiros reaproveitados.")]
    [SerializeField] private GameObject[] tiros;

    [Header("Dash")]
    [SerializeField] private TrailRenderer tr;
    [Tooltip("Multiplicador da velocidade durante o dash. Distância = speed * dashingPower * dashingTime.")]
    [SerializeField] private float dashingPower = 3f;
    [Tooltip("Duração do dash, em segundos. A nave fica invulnerável durante esse tempo.")]
    [SerializeField] private float dashingTime = 0.2f;
    [Tooltip("Tempo, em segundos, entre o fim de um dash e a liberação do próximo.")]
    [SerializeField] private float dashCooldown = 2f;

    private Rigidbody2D body;
    private SpriteRenderer sprite;
    private Animator anim;
    private Color corSprite;

    private Vector2 move;
    private float horizontalInput;
    private float verticalInput;

    private float cooldownTimer;
    private bool canDash = true;
    private bool isDashing;
    private Vector2 dashDirection;
    private int fontesDeInvulnerabilidade;

    /// <summary>
    /// Indica se a nave está imune a dano no momento (por dash ou por dano recente).
    /// </summary>
    public bool EstaInvulneravel => fontesDeInvulnerabilidade > 0;

    private void Awake() {
        body = GetComponent<Rigidbody2D>();
        anim = GetComponent<Animator>();
        sprite = GetComponent<SpriteRenderer>();
        corSprite = sprite.material.color;

        dead = false;
        VidaAtual = vidaInicial;
        canDash = true;
        isDashing = false;
        cooldownTimer = attackCooldown;
        fontesDeInvulnerabilidade = 0;
        Physics2D.IgnoreLayerCollision(camadaNave, camadaPerigo, false);

        fogo.SetActive(true);
        cooldown.SetActive(true);
    }
    
    private void Update() {
        horizontalInput = Input.GetAxisRaw("Horizontal");
        verticalInput = Input.GetAxisRaw("Vertical");
        move = new Vector2(horizontalInput, verticalInput).normalized;

        if (!GameManager.JogoPausado) {
            anim.SetBool("Up", verticalInput > 0.01f);
            anim.SetBool("Right", horizontalInput > 0.01f);
            anim.SetBool("Left", horizontalInput < -0.01f);
        }

        cooldownTimer += Time.deltaTime;

        if (!Input.GetButton("Fire1"))
            return;

        if (GameManager.dashAtivo) {
            if (CanDash())
                StartCoroutine(Dash());
        } else if (GameManager.ataqAtivo) {
            if (cooldownTimer >= attackCooldown && CanAttack())
                Attack();
        }
    }

    private void FixedUpdate() {
        Vector2 velocidade = isDashing
            ? speed * dashingPower * dashDirection
            : speed * move;

        Vector2 destino = body.position + velocidade * Time.fixedDeltaTime;
        destino.x = Mathf.Clamp(destino.x, -limitX, limitX);
        destino.y = Mathf.Clamp(destino.y, -limitY, limitY);
        body.MovePosition(destino);
    }

    /// <summary>
    /// Verifica se a nave pode atirar: o jogo não pode estar pausado e a nave não pode estar morta.
    /// O cooldown do tiro é verificado à parte.
    /// </summary>
    /// <returns><c>true</c> se o tiro é permitido; caso contrário, <c>false</c>.</returns>
    public bool CanAttack() {
        return !GameManager.JogoPausado && !dead;
    }

    /// <summary>
    /// Verifica se um novo dash pode começar: precisa estar fora do cooldown, sem outro dash em
    /// andamento, viva, com o jogo despausado e com alguma direção pressionada.
    /// </summary>
    /// <returns><c>true</c> se o dash é permitido; caso contrário, <c>false</c>.</returns>
    private bool CanDash() {
        return canDash && !isDashing && !dead && !GameManager.JogoPausado && move != Vector2.zero;
    }

    /// <summary>
    /// Dispara um tiro: toca o som e a animação, reinicia o cooldown e posiciona um tiro livre
    /// do pool no <see cref="firePoint"/>.
    /// </summary>
    private void Attack() {
        shootSound.PlayOneShot(shootSound.clip, 0.75f);
        anim.SetTrigger("Ataq");
        cooldownTimer = 0f;

        GameObject tiro = tiros[FindTiro()];
        tiro.transform.position = firePoint.position;
        tiro.GetComponent<Tiro>().SetDirection(Mathf.Sign(transform.localScale.y));
    }

    /// <summary>
    /// Procura no pool um tiro que não esteja em uso.
    /// </summary>
    /// <returns>O índice do primeiro tiro inativo, ou 0 se todos estiverem em uso (o primeiro é reaproveitado).</returns>
    private int FindTiro() {
        for (int i = 0; i < tiros.Length; i++) {
            if (!tiros[i].activeInHierarchy)
                return i;
        }
        return 0;
    }

    /// <summary>
    /// Executa o dash: trava a direção atual, deixa a nave invulnerável e com rastro durante
    /// <see cref="dashingTime"/> e libera o próximo dash depois de <see cref="dashCooldown"/>.
    /// O deslocamento em si acontece no <see cref="FixedUpdate"/> enquanto <c>isDashing</c> for verdadeiro.
    /// </summary>
    private IEnumerator Dash() {
        canDash = false;
        isDashing = true;
        dashDirection = move;

        anim.SetTrigger("Dash");
        dashSound.Play();
        tr.emitting = true;
        AdicionarInvulnerabilidade();

        yield return new WaitForSeconds(dashingTime);

        RemoverInvulnerabilidade();
        tr.emitting = false;
        isDashing = false;

        yield return new WaitForSeconds(dashCooldown);
        PodeDasha();
    }

    /// <summary>
    /// Libera o dash novamente. É chamado ao fim do cooldown e pode ser chamado por eventos de animação.
    /// </summary>
    public void PodeDasha() {
        canDash = true;
    }

    /// <summary>
    /// Aplica dano à nave. Se ela sobreviver, fica invulnerável por <see cref="invulne"/> segundos;
    /// se a vida chegar a zero, começa a animação de morte. O dano é ignorado se a nave estiver
    /// invulnerável ou já sem vida.
    /// </summary>
    /// <param name="dano">Quantidade de vida a ser retirada.</param>
    public void TomaDano(int dano) {
        if (VidaAtual <= 0 || EstaInvulneravel)
            return;

        VidaAtual -= dano;

        if (VidaAtual > 0) {
            StartCoroutine(FicaInvulneravel());
            anim.SetTrigger("hurt");
        } else {
            GameManager.explodeSound.PlayOneShot(GameManager.explodeSound.clip, 0.75f);
            Physics2D.IgnoreLayerCollision(camadaNave, camadaPerigo, true);
            anim.SetTrigger("die");
        }
    }

    /// <summary>
    /// Recupera vida ao coletar um item, sem passar de <see cref="vidaMaxima"/>.
    /// Não tem efeito se a nave já estiver sem vida.
    /// </summary>
    /// <param name="valor">Quantidade de vida a ser somada.</param>
    public void AddVida(int valor) {
        if (VidaAtual <= 0)
            return;

        coletou.PlayOneShot(coletou.clip, 0.75f);
        VidaAtual = Mathf.Min(VidaAtual + valor, vidaMaxima);
    }

    /// <summary>
    /// Finaliza a morte da nave: marca como morta, mostra o objeto de morte e desliga
    /// movimento, dash e efeitos. Chamado por evento no fim da animação "die".
    /// </summary>
    public void Morreu() {
        morte.SetActive(true);
        dead = true;
        isDashing = false;
        tr.emitting = false;
        fogo.SetActive(false);
        cooldown.SetActive(false);
        speed = 0f;
    }

    /// <summary>
    /// Deixa a nave invulnerável e semitransparente por <see cref="invulne"/> segundos depois de levar dano.
    /// </summary>
    private IEnumerator FicaInvulneravel() {
        AdicionarInvulnerabilidade();
        DefinirTransparencia(0.5f);

        yield return new WaitForSeconds(invulne);

        DefinirTransparencia(1f);
        RemoverInvulnerabilidade();
    }

    /// <summary>
    /// Registra uma fonte de invulnerabilidade (dash ou dano). Na primeira fonte ativa,
    /// desliga a colisão entre a nave e os objetos perigosos.
    /// </summary>
    private void AdicionarInvulnerabilidade() {
        fontesDeInvulnerabilidade++;

        if (fontesDeInvulnerabilidade == 1)
            Physics2D.IgnoreLayerCollision(camadaNave, camadaPerigo, true);
    }

    /// <summary>
    /// Encerra uma fonte de invulnerabilidade. A colisão só volta quando nenhuma fonte
    /// estiver ativa e a nave ainda tiver vida.
    /// </summary>
    private void RemoverInvulnerabilidade() {
        fontesDeInvulnerabilidade = Mathf.Max(0, fontesDeInvulnerabilidade - 1);

        if (fontesDeInvulnerabilidade == 0 && VidaAtual > 0)
            Physics2D.IgnoreLayerCollision(camadaNave, camadaPerigo, false);
    }

    /// <summary>
    /// Altera a transparência do sprite da nave.
    /// </summary>
    /// <param name="alfa">Opacidade entre 0 (invisível) e 1 (totalmente opaco).</param>
    private void DefinirTransparencia(float alfa) {
        corSprite.a = alfa;
        sprite.material.color = corSprite;
    }

    /// <summary>
    /// Encerra a partida: avisa o <see cref="GameManager"/>, deixa o jogo em câmera lenta
    /// e destrói a nave. Chamado por evento de animação.
    /// </summary>
    public void Desabilito() {
        gm.GameOver();
        Time.timeScale = 0.25f;
        Destroy(gameObject);
    }
}
