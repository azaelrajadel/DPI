// Las opciones del menú se habilitan en el servidor (Views/Shared/_Menu.cshtml) según Session["opMenu"].

// ---------- Protección antiforgery (CSRF) ----------
// El layout emite el token en un formulario oculto (#formAntiForgeryDPI). Se envía en la cabecera
// RequestVerificationToken de TODAS las peticiones AJAX de jQuery al mismo origen que pueden cambiar datos (POST, PUT,
// DELETE...; también las que suben ficheros con FormData). El servidor lo valida con [ValidarAntiForgeryTokenAjax].
function tokenAntiForgery() {
    var campo = $('#formAntiForgeryDPI input[name="__RequestVerificationToken"]');
    if (!campo.length) campo = $('input[name="__RequestVerificationToken"]').first();
    return campo.val() || '';
}

// true si la URL (relativa o absoluta) es del mismo origen que la página: el token nunca se envía a otro sitio.
function esMismoOrigen(url) {
    if (!url) return true;
    if (typeof URL === 'function') {
        try {
            return new URL(url, window.location.href).origin === window.location.origin;
        } catch (e) {
            return false;
        }
    }
    // Navegadores sin URL: solo las URL relativas (sin esquema ni "//").
    return !/^([a-z][a-z0-9+.\-]*:)?\/\//i.test(url);
}

// Se ejecuta para cada $.ajax/$.post (antes de enviarla, aunque tenga global: false).
$.ajaxPrefilter(function (opciones, opcionesOriginales, xhr) {
    if (/^(GET|HEAD|OPTIONS|TRACE)$/i.test(opciones.type || 'GET')) return;
    if (opciones.crossDomain || !esMismoOrigen(opciones.url)) return;
    var token = tokenAntiForgery();
    if (token) xhr.setRequestHeader('RequestVerificationToken', token);
});

// Texto del mensaje de una respuesta JSON del servidor: message (acciones que responden { success, message }), Message,
// ErrorMessage o ActionMessage (ProjectActionResult, p. ej. el del filtro de proyecto activo o el de la sesión de
// seguridad caducada), el primero que tenga texto. Si no hay ninguno (o la respuesta no es un objeto), porDefecto (o
// ''). Devuelve TEXTO: para pintarlo en un diálogo que interpreta HTML (showAlert, setContent) hay que escaparlo con
// escaparHtml.
function mensajeDeRespuesta(response, porDefecto) {
    var campos = ['message', 'Message', 'ErrorMessage', 'ActionMessage'];
    if (response !== null && typeof response === 'object') {
        for (var i = 0; i < campos.length; i++) {
            var valor = response[campos[i]];
            if (typeof valor === 'string' && /\S/.test(valor)) return valor;
        }
    }
    return porDefecto === undefined || porDefecto === null ? '' : porDefecto;
}

function selectMenuItem(idParent, idChild) {
    if (idParent !== '' && idParent !== null) {
        var parent = document.getElementById(idParent);
        var isExpanded = parent.attributes.getNamedItem('aria-expanded') === 'true';
        if (!isExpanded) {
            parent.click();
        }
    }
    if (idChild !== '' && idChild !== null) {
        var child = document.getElementById(idChild);
        child.classList.add('selected-menu-item');
    }
}

function addRequestVerificationToken(data, formId) {
    var form = $('#' + formId);
    data.__RequestVerificationToken = $('input[name=__RequestVerificationToken]', form).val();
    return data;
}

function formSubmit(url, url2, byParams, paramsObj, formId, btnText, btnRedirect = false, antiForgeryToken = false, codeSnippets = function () { }) {
    var serializeForm = function (frmId) {
        var strSerialized = '';
        $.each(
            frmId.split(','),
            function (key, value) {
                var form = $("#" + value);
                strSerialized += '&' + form.serialize();
            });
        return strSerialized.slice(1);
        
    };
    
    var data = byParams ? JSON.stringify(paramsObj) : serializeForm(formId);
    var contentType = byParams ? 'application/json;charset=utf-8' : 'application/x-www-form-urlencoded; charset=UTF-8';
    var ajaxHeaders = antiForgeryToken ? addRequestVerificationToken({}, formId) : {};
    $.confirm(
        {
            theme: 'bootstrap',
            animation: 'scale',
            columnClass: 'col-md-4',
            type: 'green',
            buttons: {
                close: {
                    text: btnText,
                    btnClass: 'btn-success'
                }
            },
            content: function () {
                var self = this;
                return $.ajax(
                    {
                        headers: ajaxHeaders,
                        data: data,
                        contentType: contentType,
                        url: url,
                        dataType: 'json',
                        method: 'POST'
                    })
                    .done(
                    function (response) {
                        self.title = response.ActionName;
                        if (response.Success) {
                                resetValidation(); //para quitar todos los mensajes de error
                                self.setContent(response.ActionMessage);
                                self.setType(response.ActionType === 'info' ? 'green' : 'orange');
                                self.setIcon('fa fa-check');
                                codeSnippets(response);
                                self.buttons.close.action = function () {
                                    if (btnRedirect) {
                                        $(location).attr('href', url2);
                                    } else {
                                        if (response.ActionRedirect && response.RedirectUrl !== '') {
                                            $(location).attr('href', response.RedirectUrl);
                                        }
                                    }
                                };
                        } else {
                                if (response.HasValidationErrors) {
                                    resetValidation(); //para quitar todos los mensajes de error
                                    $.each(formId.split(','), function (key, form) {
                                        showErrorMessages(response.Errors, $("#" + form));
                                    });
                                    var msg = '</br></br><p style="color:red; font-size:12px">';
                                    for (var i = 0; i < response.Errors.length; i++) {
                                        msg += escaparHtml(response.Errors[i].Value) + '</br>';
                                    }
                                    msg += '</p>';
                                    self.setContent(response.ErrorMessage + msg);
                                    self.setColumnClass('col-md-6');
                                    self.setIcon('fa fa-warning');
                                    self.setType('red');
                                    self.buttons.close.addClass('btn-danger');
                                    
                                } else {
                                    self.setContent(response.ErrorMessage);
                                    self.setType('red');
                                    self.setIcon('fa fa-warning');
                                    self.buttons.close.addClass('btn-danger');
                                }
                            }
                        })
                    .fail(
                    function (m) {
                            self.title = 'Error';
                            self.setType('red');
                            self.setIcon('fa fa-warning');
                            self.buttons.close.addClass('btn-danger');
                            self.setContent(escaparHtml(mensajeDeRespuesta(m.responseJSON, 'Ocurrió algún error.')));
                        });
            }
        }
    );
}

function formSubmitExt(url, url2, byParams, paramsObj, formId, btnText, btnOkText, btnCancelText,
    btnRedirect = false, askTitle, askMessage, antiForgeryToken = false, codeSnippets) {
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
                        formSubmit(url, url2, byParams, paramsObj, formId, btnText, btnRedirect, antiForgeryToken, codeSnippets);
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

function ajaxRequest(url, byParams, paramsObj, formId, title, message, btnText, codeSnippets = function () { }) {
    var serializeForm = function (frmId) {
        var strSerialized = '';
        $.each(
            frmId.split(','),
            function (key, value) {
                var form = $("#" + value);
                strSerialized += '&' + form.serialize();
            });
        return strSerialized.slice(1);
    };
    var data = byParams ? JSON.stringify(paramsObj) : serializeForm(formId);
    var contentType = byParams ? 'application/json;charset=utf-8' : 'application/x-www-form-urlencoded; charset=UTF-8';
    var dlg = $.confirm(
        {
            lazyOpen: true,
            theme: 'bootstrap',
            animation: 'scale',
            type: 'green',
            icon: 'fa fa-spinner fa-spin',
            title: title,
            content: message,
            buttons: {
                close: {
                    text: btnText,
                    btnClass: 'btn-danger'
                }
            },
            onOpenBefore: function () {
                var self = this;
                self.buttons.close.hide();
            }
        });

    dlg.open();
    $.ajax(
        {
            data: data,
            contentType: contentType,
            url: url,
            dataType: 'json',
            method: 'POST'
        })
        .done(function (response) {
            if (response.Success) {
                resetValidation();
                codeSnippets(response);
                dlg.close();
            } else {
                dlg.title = response.ActionName;
                dlg.buttons.close.show();
                if (response.HasValidationErrors) {
                    resetValidation();
                    $.each(
                        formId.split(','),
                        function (key, form) {
                            showErrorMessages(response.Errors, $("#" + form));
                        });
                    var msg = '</br></br><p style="color:red; font-size:12px">';
                    for (var i = 0; i < response.Errors.length; i++) {
                        msg += escaparHtml(response.Errors[i].Value) + '</br>';
                    }
                    msg += '</p>';
                    dlg.setContent(response.ErrorMessage + msg);
                    dlg.setColumnClass('col-md-6');
                    dlg.setIcon('fa fa-warning');
                    dlg.setType('red');
                } else {
                    dlg.setContent(response.ErrorMessage);
                    dlg.setType('red');
                    dlg.setIcon('fa fa-warning');
                }
            }
        })
        .fail(
            function (m) {
                dlg.title = 'Error';
                dlg.setType('red');
                dlg.setIcon('fa fa-warning');
                dlg.buttons.close.show();
                dlg.buttons.close.addClass('btn-danger');
                dlg.setContent(escaparHtml(mensajeDeRespuesta(m.responseJSON, 'Ocurrió algún error.')));
            });
}

function ajaxRequestLess(url, byParams, paramsObj, formId, title, message, btnText, codeSnippets = function () { }, codeSnippetsAfter = function () { }) {
    // Version limitada del ajaxRequest. Elimina toda la parte visual para ganar en velocidad
    
    var serializeForm = function (frmId) {
        var strSerialized = '';
        $.each(
            frmId.split(','),
            function (key, value) {
                var form = $("#" + value);
                strSerialized += '&' + form.serialize();
            });
        return strSerialized.slice(1);
    };
    var data = byParams ? JSON.stringify(paramsObj) : serializeForm(formId);
    var contentType = byParams ? 'application/json;charset=utf-8' : 'application/x-www-form-urlencoded; charset=UTF-8';
    var dlg = $.confirm(
        {
            lazyOpen: true,
            theme: 'bootstrap',
            animation: 'scale',
            type: 'green',
            icon: 'fa fa-spinner fa-spin',
            title: title,
            content: message,
            buttons: {
                close: {
                    text: btnText,
                    btnClass: 'btn-danger'
                }
            },
            onOpenBefore: function () {
                var self = this;
                self.buttons.close.hide();
            },
            onDestroy: function () {
                codeSnippetsAfter();
            }
        });
    
    //dlg.open();
    $.ajax(
        {
            data: data,
            contentType: contentType,
            url: url,
            dataType: 'json',
            method: 'POST'
        })
        .done(function (response) {
            if (response.Success) {
                resetValidation();
                codeSnippets(response);
                if (dlg) {
                    dlg.close();
                }
            } else {
                dlg.open();
                dlg.title = response.ActionName;
                dlg.buttons.close.show();
                if (response.HasValidationErrors) {
                    resetValidation();
                    $.each(
                        formId.split(','),
                        function (key, form) {
                            showErrorMessages(response.Errors, $("#" + form));
                        });
                    var msg = '</br></br><p style="color:red; font-size:12px">';
                    for (var i = 0; i < response.Errors.length; i++) {
                        msg += escaparHtml(response.Errors[i].Value) + '</br>';
                    }
                    msg += '</p>';
                    dlg.setContent(response.ErrorMessage + msg);
                    dlg.setColumnClass('col-md-6');
                    dlg.setIcon('fa fa-warning');
                    dlg.setType('red');
                    
                } else {
                    dlg.setContent(response.ErrorMessage);
                    dlg.setType('red');
                    dlg.setIcon('fa fa-warning');
                }
            }
        })
        .fail(function (m) {
                dlg.title = 'Error';
                dlg.setType('red');
                dlg.setIcon('fa fa-warning');
                dlg.buttons.close.show();
                dlg.buttons.close.addClass('btn-danger');
                dlg.setContent(escaparHtml(mensajeDeRespuesta(m.responseJSON, 'Ocurrió algún error.')));
            });
}

function ajaxRequestLessOnModal(url, byParams, paramsObj, formId, title, message, btnText, codeSnippets = function () { }, codeSnippetsAfter = function () { }) {
    // Version limitada del ajaxRequest. Elimina toda la parte visual para ganar en velocidad

    var serializeForm = function (frmId) {
        var strSerialized = '';
        $.each(
            frmId.split(','),
            function (key, value) {
                var form = $("#" + value);
                strSerialized += '&' + form.serialize();
            });
        return strSerialized.slice(1);
    };
    var data = byParams ? JSON.stringify(paramsObj) : serializeForm(formId);
    var contentType = byParams ? 'application/json;charset=utf-8' : 'application/x-www-form-urlencoded; charset=UTF-8';
    $.ajax(
        {
            data: data,
            contentType: contentType,
            url: url,
            dataType: 'json',
            method: 'POST'
        })
        .done(function (response) {
            if (response.Success) {
                resetValidation();
                codeSnippets(response);
                
            } else {
                if (response.HasValidationErrors) {
                    resetValidation();
                    $.each(
                        formId.split(','),
                        function (key, form) {
                            showErrorMessages(response.Errors, $("#" + form));
                        });
                    var msg = '</br></br><p style="color:red; font-size:12px">';
                    for (var i = 0; i < response.Errors.length; i++) {
                        msg += escaparHtml(response.Errors[i].Value) + '</br>';
                    }
                    msg += '</p>';

                    codeSnippetsAfter(response);
                    
                } else {
                    //dlg.setContent(response.ErrorMessage);
                    //dlg.setType('red');
                    //dlg.setIcon('fa fa-warning');
                }
            }
        })
        .fail(function (m) {
            //dlg.title = 'Error';
            //dlg.setType('red');
            //dlg.setIcon('fa fa-warning');
            //dlg.buttons.close.show();
            //dlg.buttons.close.addClass('btn-danger');
            //dlg.setContent('Ocurri&oacute; alg&uacute;n error.');
        });
}

function ajaxRequestExt(url, byParams, paramsObj, formId, title, message, btnText,
    autoIncrement = false, step = 5, timeInterval = 1000, alreadyOpen = false, dlg = null, codeSnippets = function () { }) {
    // Version extendida del ajaxRequest. Tiene una barra de progreso. Es una función que puede ser recursiva.
    // 
    // autoIncrement: Si es 'true' la barra de progreso aumenta automáticamente de acuerdo al step y timeInterval.
    // step         : valor en que se incrementa la barra de progreso.
    // timeInterval : intervalo de tiempo para ir aumentando la barra de progreso.
    // alreadyOpen  : pasar siempre la primera vez con valor 'false' para que se cree el dialogo. El resto de las veces en 'false'
    // dlg          : el objeto dialogo para las llamadas recursivas.
    // 
    // Si autoIncrement es 'false' entonces el incremento se hace a través del controlador. Para ello devolver en cada iteración
    // además de los parámetros propios del controlador,
    // Progress        = true. Para decirle que sigue el propgreso de la barra,
    // CurrentProgress = valor numerico. Es el valor en que se incrementa la barra.
    // iterNumber      = valor numérico. Es el número de iteración. Se incrementa en el controlador.
    var globalInterval = null;
    if (!alreadyOpen) {
        var msg;
        if (autoIncrement) {
            var htmlMsg =
                '<div> <p style="font-size:14px">' +
                message +
                '</p > </div >' +
                '<div class="progress">' +
                '   <div id="dynamic" class="progress-bar progress-bar-striped progress-bar-animated" role= "progressbar" style= "width: 0%" aria-valuenow="0" aria-valuemin="0" aria-valuemax="100" ></div >' +
                '</div >';
            msg = function () {
                var currentProgress = 0;
                var interval = setInterval(function () {
                    currentProgress += step;
                    if (currentProgress > 100) {
                        currentProgress = 100;
                    }
                    $("#dynamic")
                        .css("width", currentProgress + "%")
                        .attr("aria-valuenow", currentProgress)
                    //  .text(parseInt(currentProgress).toString() + "%");
                    if (currentProgress >= 100) currentProgress = 0;
                    //clearInterval(interval);
                },
                    timeInterval);
                globalInterval = interval;
                return htmlMsg;
            };
        } else {
            msg = '<div> <p style="font-size:14px">' +
                message +
                '</p > </div >' +
                '<div class="progress">' +
                '   <div id="dynamic" class="progress-bar progress-bar-striped progress-bar-animated" role= "progressbar" style= "width: 0%" aria-valuenow="0" aria-valuemin="0" aria-valuemax="100" ></div >' +
                '</div >';
        }
        dlg = $.confirm(
            {
                lazyOpen: true,
                theme: 'bootstrap',
                animation: 'scale',
                type: 'green',
                icon: 'fa fa-spinner fa-spin',
                columnClass: 'medium',
                title: title,
                content: msg,
                buttons: {
                    close: {
                        text: btnText,
                        btnClass: 'btn-danger'
                    }
                },
                onOpenBefore: function () {
                    var self = this;
                    self.buttons.close.hide();
                }
            });
        dlg.open();
        alreadyOpen = true;
    }
    var serializeForm = function (frmId) {
        var strSerialized = '';
        $.each(
            frmId.split(','),
            function (key, value) {
                var form = $("#" + value);
                strSerialized += '&' + form.serialize();
            });
        return strSerialized.slice(1);
    };
    var data = byParams ? JSON.stringify(paramsObj) : serializeForm(formId);
    var contentType = byParams ? 'application/json;charset=utf-8' : 'application/x-www-form-urlencoded; charset=UTF-8';

    $.ajax(
        {
            data: data,
            contentType: contentType,
            url: url,
            dataType: 'json',
            method: 'POST'
        })
        .done(function (response) {
            var dialog = dlg;
            if (response.Data !== null && response.Data !== undefined) {
                if (response.Data.Progress !== null && response.Data.Progress !== undefined) {
                    if (response.Data.Progress) {
                        $("#dynamic")
                            .css("width", response.Data.CurrentProgress + "%")
                            .attr("aria-valuenow", response.Data.CurrentProgress)
                            .text(parseInt(response.Data.CurrentProgress).toString() + "%");
                        ajaxRequestExt(url,
                            byParams,
                            response.Data,
                            formId,
                            title,
                            message,
                            btnText,
                            autoIncrement,
                            step,
                            timeInterval,
                            alreadyOpen,
                            dialog,
                            codeSnippets
                        );
                    } else {
                        resetValidation();
                        if (autoIncrement) {
                            clearInterval(globalInterval);
                        }
                        dialog.close();
                        codeSnippets(response);
                    }
                } else {
                    resetValidation();
                    if (autoIncrement) {
                        clearInterval(globalInterval);
                    }
                    dialog.close();
                    codeSnippets(response);
                }
            }
            else if (response.Success) {
                resetValidation();
                if (autoIncrement) {
                    clearInterval(globalInterval);
                }
                dialog.close();
                codeSnippets(response);
            } else {
                dialog.title = response.ActionName;
                dialog.buttons.close.action = function () {
                    if (response.ActionRedirect && response.RedirectUrl !== '') {
                        $(location).attr('href', response.RedirectUrl);
                    }
                };
                dialog.buttons.close.show();
                if (response.HasValidationErrors) {
                    resetValidation();
                    $.each(
                        formId.split(','),
                        function (key, form) {
                            showErrorMessages(response.Errors, $("#" + form));
                        });
                    var emsg = '</br></br><p style="color:red; font-size:12px">';
                    for (var i = 0; i < response.Errors.length; i++) {
                        emsg += escaparHtml(response.Errors[i].Value) + '</br>';
                    }
                    emsg += '</p>';
                    dialog.setContent(response.ErrorMessage + emsg);
                    dialog.setColumnClass('col-md-6');
                    dialog.setIcon('fa fa-warning');
                    dialog.setType('red');
                } else {
                    dialog.setContent(response.ErrorMessage);
                    dialog.setType('red');
                    dialog.setIcon('fa fa-warning');
                }
            }
        })
        .fail(
            function (m) {
                var dialog = dlg;
                dialog.title = 'Error';
                dialog.setType('red');
                dialog.setIcon('fa fa-warning');
                dialog.buttons.close.show();
                dialog.buttons.close.addClass('btn-danger');
                dialog.setContent(escaparHtml(mensajeDeRespuesta(m.responseJSON, 'Ocurrió algún error.')));
            });
}

function showErrorMessages(errors, context) {
    $.each(
        errors,
        function (i, error) {
            var key = error.Key;
            if (error.Key.indexOf('.') >= 0) {
                //key = error.Key.split('.')[1];
                key = key.substring(error.Key.indexOf('.') + 1, error.Key.length);
            }
            $("[data-valmsg-for='" + key + "']", context)
                .text(error.Value)
                .removeClass("field-validation-valid")
                .addClass("field-validation-error");
        });
}

function resetValidation() {
    $('.field-validation-error').html("");
}

function showAlert(type, title, msg, btn1, btn2 = '', btn1Cs = null, btn2Cs = null, btn1Keys = 'enter', btn2Keys = 'esc') {
    var alertType = type === 'info' ? 'green' : type === 'error' ? 'red' : 'orange';
    var alertIcon = type === 'info' ? 'fa fa-check' : type === 'error' ? 'fa fa-warning' : 'fa fa-question';
    $.confirm(
        {
            theme: 'bootstrap',
            animation: 'scale',
            title: title,
            content: msg,
            type: alertType,
            icon: alertIcon,
            buttons: {
                confirm: {
                    text: btn1,
                    btnClass: 'btn-primary',
                    keys: [btn1Keys],
                    action: function () {
                        if (btn1Cs !== null) {
                            btn1Cs();
                        }
                    }
                },
                cancel: {
                    text: btn2,
                    keys: [btn2Keys],
                    action: function () {
                        if (btn2Cs !== null) {
                            btn2Cs();
                        }
                    }
                }
            },
            onOpenBefore: function () {
                if (type === 'error' || type === 'info') {
                    this.buttons.cancel.hide();
                }
            }
        });
}

function redirectProject(url) {
    $(location).attr('href', url);
}

function configureCanvas(cvId) {
    var canvas = document.getElementById(cvId);
    var context = canvas.getContext('2d');
    var cvStyle = getComputedStyle(canvas);
    var w = cvStyle.width;
    var h = cvStyle.height;
    canvas.width = w.split('px')[0];
    canvas.height = h.split('px')[0];
    return context;
}

function loadImageToCanvas(ctx, imageSrc, positionType) {
    var img = new Image();
    img.onload = function () {
        //ctx.drawImage(img, 0, 0, ctx.canvas.width, ctx.canvas.height);
        writeLabelToImage(ctx, positionType);
    };
    img.src = imageSrc;
}

function writeLabelToImage(ctx, position) {
    switch (position) {
        case 1:  // Implantaciones perpendiculares
            //ctx.font = '14px Arial';
            ctx.fillStyle = 'red';
            ctx.fillText('1200.00', 100, 100);
            break;
        case 2: // Implantaciones paralelas
            ctx.font = '12px Arial';
            ctx.fillStyle = 'red';
            ctx.fillText('1300.00', 105, 370);
            break;
        case 3:  // Niveles
            ctx.font = '12px Arial';
            ctx.fillStyle = 'red';
            ctx.fillText('1800.00', 200, 270);
            break;
        default:
    }
}