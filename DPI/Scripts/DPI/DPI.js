$(function () {
    $('[data-toogle="tooltip"]').tooltip()
})


$('.nav li.disabled a').click(function (ev) {
    ev.preventDefault();
    return false;
});

$('p.card-label').click(function () {
    var item = jQuery(this).attr("data-tooltip");
    $("#" + item).focus();
})

//TODO:Para futuro proyecto utilizo el MultiCota, poniendo el nombre de la clase
$('input.txtImagen').blur(function () {
    var item = jQuery(this).attr("lblImagen");
    var valor = this.value;
    
    $("#" + item).html(new Number(valor).toLocaleString("de-DE"));

})

$('input.txtImagenMultCota').blur(function () {
    var item = jQuery(this).attr("lblImagen");
    var valor = this.value;

    ////hay pantallas donde se ponen dos labels apuntando a la misma cota
    ////para ese caso recorro las cotas
    ////para el caso de 1 sola , se utiliza el ejemplo de arriba 
    //$("#contenedorImagen p ").each(function () {
    //    let label = $(this);
    //    if (label.attr("id") == item) {
    //        label.html(new Number(valor).toLocaleString("de-DE"));
    //    };
    //});

    //lo he resuelto con un selector de clase
    $("." + item).html(new Number(valor).toLocaleString("de-DE"));


})

$('input.txtImagenMultCota_Mitad').blur(function () {
    var item = jQuery(this).attr("lblImagen");
    var valor = this.value / 2;
    $("." + item).html(new Number(valor).toLocaleString("de-DE"));
})


// Calculo de resultados finales

function calcularResultados(url1, url2) {
    var paramsObj = {
        //iteracion : 1
    };
    var formId = '';
    var title = 'Calcular Resultados de Detalle';
    var msg = 'Calculando los Resultados de Detalle...';
    var btnText = 'Aceptar';

    var askTitle = 'Confirmar';
    var askMessage = 'Se procederá a calcular los Resultados de Detalle. Desea Continuar?';
    var btnOkText = 'Aceptar';
    var btnCancelText = 'Cancelar';
    $.confirm(
        {
            icon: 'fa fa-question',
            theme: 'bootstrap',
            animation: 'scale',
            type: 'orange',
            title: askTitle,
            content: askMessage,
            buttons: {
                confirm: {
                    text: btnOkText,
                    btnClass: 'btn-primary',
                    keys: ['enter'],
                    action: function () {
                        ajaxRequestExt(url1, true, paramsObj, formId, title, msg, btnText, true, 7, 100, false, null, function (response) {
                            if (response.ActionType == "info") {
                                showAlert('info', title, response.ActionMessage, 'Aceptar', null, function () {
                                    $(location).attr('href', url2);
                                });
                            }
                            else {
                                showAlert('error', title, response.ErrorMessage, 'Aceptar', null, function () {
                                    //$(location).attr('href', url2);
                                });
                            }

                        })
                    }
                },
                cancel: {
                    text: btnCancelText,
                    keys: ['esc'],
                    action: function () { }
                }
            }
        }
    );
}