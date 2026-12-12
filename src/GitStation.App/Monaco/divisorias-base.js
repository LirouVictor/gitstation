import { texto } from './localizacao.js';

const MinimoEmPixels = 140;

export function ligarDivisoriasDaBase(notificar) {
    const grade = document.getElementById('comparacao-base');
    const divisorias = [...document.querySelectorAll('.gs-divisoria-base')];
    let preferidas = [1 / 3, 1 / 3, 1 / 3];
    let largura = 0;
    let arrasto = null;
    let quadro = 0;

    function minimo() {
        return Math.min(MinimoEmPixels / largura, 1 / 3);
    }

    function largurasVisiveis() {
        const piso = minimo();
        if (preferidas.every(p => p >= piso)) return preferidas;
        const extras = preferidas.map(p => Math.max(0, p - piso));
        const soma = extras.reduce((total, parte) => total + parte, 0);
        return extras.map(p => soma ? piso + p / soma * (1 - 3 * piso) : piso);
    }

    function limites(partes, indice) {
        const piso = minimo();
        return indice === 0 ? [piso, 1 - partes[2] - piso] : [partes[0] + piso, 1 - piso];
    }

    const percentual = proporcao => (proporcao * 100) + '%';

    function aplicar() {
        const partes = largurasVisiveis();
        const posicoes = [partes[0], partes[0] + partes[1]];
        grade.style.setProperty('--larguras-base', partes.map(percentual).join(' '));
        grade.parentElement.style.setProperty('--divisa', percentual(posicoes[0]));
        grade.parentElement.style.setProperty('--divisa-direita', percentual(posicoes[1]));
        divisorias.forEach((controle, i) => {
            const [min, max] = limites(partes, i);
            controle.setAttribute('aria-valuemin', Math.round(min * 100));
            controle.setAttribute('aria-valuemax', Math.round(max * 100));
            controle.setAttribute('aria-valuenow', Math.round(posicoes[i] * 100));
        });
        return partes;
    }

    function mover(indice, posicao, partes) {
        const [min, max] = limites(partes, indice);
        const divisa = Math.max(min, Math.min(max, posicao));
        preferidas = indice === 0 ? [divisa, 1 - divisa - partes[2], partes[2]]
            : [partes[0], divisa - partes[0], 1 - divisa];
    }

    function finalizar(evento) {
        if (arrasto?.ponteiro !== evento.pointerId) return;
        if (quadro) cancelAnimationFrame(quadro);
        quadro = 0;
        mover(arrasto.indice, arrasto.posicao, arrasto.partes);
        arrasto = null;
        notificar(aplicar());
    }

    divisorias.forEach((controle, indice) => {
        controle.setAttribute('aria-label', indice === 0
            ? texto('MonacoDivisoriaAtualBase', 'Largura da branch atual e da base')
            : texto('MonacoDivisoriaBaseCommit', 'Largura da base e do commit recebido'));
        controle.title = texto('MonacoRedimensionarColuna', 'Arraste ou use as setas para a esquerda e para a direita');
        controle.addEventListener('pointerdown', evento => {
            if (evento.button !== 0 || !evento.isPrimary || !largura) return;
            const partes = largurasVisiveis();
            const posicao = indice === 0 ? partes[0] : partes[0] + partes[1];
            arrasto = { ponteiro: evento.pointerId, x: evento.clientX, inicio: posicao, posicao, partes, indice };
            controle.focus({ preventScroll: true });
            controle.setPointerCapture(evento.pointerId);
            evento.preventDefault();
        });
        controle.addEventListener('pointermove', evento => {
            if (arrasto?.ponteiro !== evento.pointerId) return;
            arrasto.posicao = arrasto.inicio + (evento.clientX - arrasto.x) / largura;
            if (!quadro) quadro = requestAnimationFrame(() => {
                quadro = 0;
                mover(indice, arrasto.posicao, arrasto.partes);
                aplicar();
            });
        });
        controle.addEventListener('pointerup', finalizar);
        controle.addEventListener('pointercancel', finalizar);
        controle.addEventListener('lostpointercapture', finalizar);
        controle.addEventListener('keydown', evento => {
            if (!largura) return;
            const partes = largurasVisiveis();
            const posicao = indice === 0 ? partes[0] : partes[0] + partes[1];
            const [min, max] = limites(partes, indice);
            if (evento.key === 'ArrowLeft') mover(indice, posicao - 16 / largura, partes);
            else if (evento.key === 'ArrowRight') mover(indice, posicao + 16 / largura, partes);
            else if (evento.key === 'Home') mover(indice, min, partes);
            else if (evento.key === 'End') mover(indice, max, partes);
            else return;
            evento.preventDefault();
            notificar(aplicar());
        });
    });

    new ResizeObserver(() => {
        const novaLargura = grade.clientWidth;
        if (novaLargura === largura) return;
        largura = novaLargura;
        if (largura) notificar(aplicar());
    }).observe(grade);
}
