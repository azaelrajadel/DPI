// Publish project specific data
(function() {
rh = window.rh;
model = rh.model;

rh.consts('DEFAULT_TOPIC', encodeURI("assets/docs/Introduccion.htm"));
rh.consts('HOME_FILEPATH', encodeURI('index.htm'));
rh.consts('START_FILEPATH', encodeURI('index.htm'));
rh.consts('HELP_ID', '13f9d77d-4453-427c-8c0c-0ad4a5c12d5f' || 'preview');
rh.consts('LNG_SUBSTR_SEARCH', 0);

model.publish(rh.consts('KEY_LNG_NAME'), "en_US");
model.publish(rh.consts('KEY_LNG'), {"Contents":"Contenido","Index":"Índice","Search":"Búsqueda","Glossary":"Glosario","Logo/Author":"Desarrollado por","Show":"Mostrar","Hide":"Ocultar","SyncToc":"Sincronizar TOC","Prev":"<<","Next":">>","Disabled Prev":"<<","Disabled Next":">>","Seperate":"|","OpenLinkInNewTab":"Abrir en nueva ficha","SearchOptions":"Opciones de búsqueda","Loading":"Cargando...","UnknownError":"Error desconocido","Logo":"Logotipo","HomeButton":"Inicio","SearchPageTitle":"Resultados de búsqueda","PreviousLabel":"Anterior","NextLabel":"Siguiente","TopicsNotFound":"No se han encontrado temas.","JS_alert_LoadXmlFailed":"Error: no se pudo cargar el archivo xml.","JS_alert_InitDatabaseFailed":"Error: no se pudo inicializar la base de datos.","JS_alert_InvalidExpression_1":"Las palabras que ha escrito no son una expresión válida.","Searching":"Buscando...","Cancel":"Cancelar","Canceled":"Cancelado","ResultsFoundText":"%1 resultado(s) encontrado(s) para %2","SearchResultsPerScreen":"Resultados de búsqueda por página","Back":"Atrás","TableOfContents":"Tabla de contenido","IndexFilterKewords":"Encontrar palabra clave","GlossaryFilterTerms":"Encontrar término","ShowAll":"Mostrar todo","HideAll":"Ocultar todo","ShowHide":"Mostrar/Ocultar","IeCompatibilityErrorMsg":"Esta página no se puede ver en Internet Explorer 8 o versiones anteriores.","NoScriptErrorMsg":"Active la compatibilidad con JavaScript en el explorador para ver esta página.","EnableAndSearch":"Mostrar resultados que incluyan todas las palabras de búsqueda","HighlightSearchResults":"Resaltar resultados de búsqueda","Print":"Imprimir","Filter":"Filtrar","SearchTitle":"Buscar","ContentFilterChanged":"Se ha cambiado el filtro de contenido, vuelva a buscar","EndOfResults":"Fin de resultados de búsqueda.","Reset":"Restablecer","NavTip":"Menú","ToTopTip":"Ir al principio","ApplyTip":"Aplicar","SidebarToggleTip":"Expandir/colapsar","Copyright":"© Copyright 2017. Todos los derechos reservados.","FavoriteBoxTitle":"Favoritos","setAsFavorites":"Añadir a favoritos","unsetAsFavorite":"Quitar de favoritos","favoritesNameLabel":"Nombre","favoritesLabel":"Favoritos","setAsFavorite":"Establecer como favorito","nofavoritesFound":"No ha marcado ninguna página como favorita.","Welcome_header":"Bienvenido a nuestro Centro de ayuda","Welcome_text":"¿En qué le podemos ayudar hoy?","FilterIntro":"Seleccione filtro(s):","SearchButtonTitle":"Buscar","ShowTopicInContext":"Haga clic aquí para ver esta página en contexto"});

model.publish(rh.consts('KEY_HEADER_DEFAULT_TITLE_COLOR'), "#ffffff");
model.publish(rh.consts('KEY_HEADER_DEFAULT_BACKGROUND_COLOR'), "#025172");
model.publish(rh.consts('KEY_LAYOUT_DEFAULT_FONT_FAMILY'), "\"Trebuchet MS\", Arial, sans-serif");

model.publish(rh.consts('KEY_HEADER_TITLE'), "DimPasi");
model.publish(rh.consts('KEY_HEADER_TITLE_COLOR'), "");
model.publish(rh.consts('KEY_HEADER_BACKGROUND_COLOR'), "");
model.publish(rh.consts('KEY_HEADER_LOGO_PATH'), "");
model.publish(rh.consts('KEY_LAYOUT_FONT_FAMILY'), "");
model.publish(rh.consts('KEY_HEADER_HTML'), "<div class='topic-header'>\
  <div class='logo' onClick='rh._.redirectToLayout()'>\
    <img src='#{logo}' />\
  </div>\
  <div class='nav'>\
    <div class='title' title='#{title}'>\
      <span onClick='rh._.redirectToLayout()'>#{title}</span>\
    </div>\
    <div class='gotohome' title='#{tooltip}' onClick='rh._.redirectToLayout()'>\
      <span>#{label}</span>\
    </div></div>\
  </div>\
<div class='topic-header-shadow'></div>\
");
model.publish(rh.consts('KEY_HEADER_CSS'), ".topic-header { background-color: #{background-color}; color: #{color}; width: calc(100%); height: 3em; position: fixed; left: 0; top: 0; font-family: #{font-family}; display: table; box-sizing: border-box; }\
.topic-header-shadow { height: 3em; width: 100%; }\
.logo { cursor: pointer; padding: 0.2em; height: calc(100% - 0.4em); text-align: center; display: table-cell; vertical-align: middle; }\
.logo img { max-height: 100%; display: block; }\
.nav { width: 100%; display: table-cell; }\
.title { width: 40%; height: 100%; float: left; line-height: 3em; cursor: pointer; }\
.gotohome { width: 60%; float: left; text-align: right; height: 100%; line-height: 3em; cursor: pointer; }\
.title span, .gotohome span { padding: 0em 1em; white-space: nowrap; text-overflow: ellipsis; overflow: hidden; display: block; }");

})();
