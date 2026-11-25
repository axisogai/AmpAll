package io.github.zz9pa.amplifree.ui.graphic

/** Builds the request sent to Claude to research a tone, and the address that opens Claude with it filled in. */
object AiPrompt {

    /** Longest song or artist text accepted, so the address stays a sensible length. */
    const val MAX_QUERY = 120

    /** Longest address (after encoding) that is trusted to survive; longer requests travel by the clipboard only. */
    const val MAX_URL_QUERY = 7000

    fun clean(query: String): String =
        query.filter { !it.isISOControl() }.trim().take(MAX_QUERY)

    private fun head(query: String): String =
        "Use a skill timbre-amplifi para criar um timbre para o Line 6 Amplifi 75 no estilo de: " + clean(query) + "."

    /**
     * The full request. When [toneJson] (the tone now loaded in the app) is given it is attached as the
     * template of parameter names and ranges, so Claude does not have to ask for one.
     */
    fun build(query: String, toneJson: String? = null): String =
        if (toneJson.isNullOrBlank()) {
            head(query) + " Se eu ainda não enviei um timbre exportado do app como molde, peça que eu envie."
        } else {
            head(query) + " Meu timbre atual do app segue abaixo; use-o como molde dos nomes e faixas dos parâmetros " +
                "(não peça outro molde):\n" + toneJson.trim()
        }

    private fun encode(s: String) = java.net.URLEncoder.encode(s, "UTF-8").replace("+", "%20")

    /**
     * https://claude.ai/new with the request already typed in (the person still has to send it). If the tone
     * is too long for an address, the address carries the request alone and says the tone was copied to paste.
     */
    fun url(query: String, toneJson: String? = null): String {
        val full = encode(build(query, toneJson))
        if (!toneJson.isNullOrBlank() && full.length > MAX_URL_QUERY) {
            val short = build(query) + " (O molde, meu timbre atual, foi copiado: cole-o na próxima mensagem.)"
            return "https://claude.ai/new?q=" + encode(short)
        }
        return "https://claude.ai/new?q=$full"
    }
}
