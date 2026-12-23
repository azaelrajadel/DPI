// Módulo Proyecto (patrón de Dimodu-project.js): crear, abrir, copiar y eliminar proyectos desde Proyecto/Index.
// Las URL las fija la vista en DPIProyecto (con Url.Action) para no depender de rutas relativas.
var DPIProyecto = {
    urlNuevo: '',
    urlCargar: '',
    urlCopiar: '',
    urlEliminar: '',
    urlIndex: ''
};

var mensajeAbandonar = 'Esta acción abandonará el proyecto actual. ¿Desea continuar?';

// Escapa un texto para mostrarlo dentro del HTML de los diálogos.
function escaparHtml(texto) {
    return $('<div/>').text(texto === null || texto === undefined ? '' : String(texto)).html();
}

// Entero con separador de miles como el servidor ("N0" en es-ES: 1.234 y 1.234.567). Se usa "de-DE" porque en el
// navegador "es-ES" no separa los números de 4 cifras.
function formatearEntero(numero) {
    return Number(numero || 0).toLocaleString('de-DE');
}

function confirmarAbandonar(url) {
    $.confirm(
        {
            icon: 'fa fa-question',
            theme: 'bootstrap',
            animation: 'scale',
            type: 'orange',
            title: 'Confirmar',
            content: mensajeAbandonar,
            buttons: {
                confirm: {
                    text: 'Aceptar',
                    btnClass: 'btn-default',
                    keys: ['enter'],
                    action: function () {
                        window.location.href = url;
                    }
                },
                cancel: {
                    text: 'Cancelar',
                    keys: ['esc'],
                    action: function () { }
                }
            }
        }
    );
}

// Nuevo proyecto: si hay uno abierto, pide confirmación antes de abandonarlo.
function createProject(proyActivo) {
    if (proyActivo != 0)
        confirmarAbandonar(DPIProyecto.urlNuevo);
    else
        window.location.href = DPIProyecto.urlNuevo;
}

// Abre el proyecto (lo deja activo en la sesión) y vuelve al listado al cerrar el mensaje.
function openProject(id, proyActivo) {
    var paramsObj = { id: id };
    if (proyActivo != 0)
        formSubmitExt(DPIProyecto.urlCargar, DPIProyecto.urlIndex, true, paramsObj, '#',
            'Cerrar', 'Aceptar', 'Cancelar', true, 'Confirmar', mensajeAbandonar, false);
    else
        formSubmit(DPIProyecto.urlCargar, DPIProyecto.urlIndex, true, paramsObj, '#', 'Cerrar', true, false);
}

// Elimina el proyecto y todos sus datos, previa confirmación.
function removeProject(id, proyectoNombre) {
    if (id === null || id === undefined) return;
    formSubmitExt(DPIProyecto.urlEliminar, DPIProyecto.urlIndex, true, { id: id }, '#',
        'Cerrar', 'Eliminar', 'Cancelar', true, 'Confirmar',
        '¿Está seguro de que desea eliminar el proyecto <b>' + escaparHtml(proyectoNombre) +
        '</b>? Se borrarán todos sus datos.', false);
}

// Crea una copia del proyecto (nombre + "_copia") con todos sus datos, previa confirmación.
function copyProject(id, proyectoNombre) {
    if (id === null || id === undefined) return;
    formSubmitExt(DPIProyecto.urlCopiar, DPIProyecto.urlIndex, true, { id: id }, '#',
        'Cerrar', 'Copiar', 'Cancelar', true, 'Confirmar',
        'Se creará un nuevo proyecto con toda la información del proyecto <b>' + escaparHtml(proyectoNombre) +
        '</b>. ¿Desea continuar?', false);
}

// Enlaza las acciones de la tabla de proyectos (filas generadas en el servidor). Cada enlace lleva data-id y
// data-nombre (codificados por Razor), de modo que el nombre nunca se inserta en código JavaScript.
function loadProjects(proyActivo) {
    'use strict';
    $('#Nuevo').on('click', function (e) {
        e.preventDefault();
        createProject(proyActivo);
    });
    var tabla = $('#projects-tbody');
    tabla.on('click', '.js-proyecto-abrir', function (e) {
        e.preventDefault();
        openProject($(this).data('id'), proyActivo);
    });
    tabla.on('click', '.js-proyecto-eliminar', function (e) {
        e.preventDefault();
        removeProject($(this).data('id'), $(this).attr('data-nombre'));
    });
    tabla.on('click', '.js-proyecto-copiar', function (e) {
        e.preventDefault();
        copyProject($(this).data('id'), $(this).attr('data-nombre'));
    });
}
