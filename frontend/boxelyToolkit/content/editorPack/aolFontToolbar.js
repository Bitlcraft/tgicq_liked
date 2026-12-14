/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/editorPack/aolFontToolbar.js

****************************************************************************
C O P Y R I G H T   A N D   C O N F I D E N T I A L I T Y   N O T I C E
****************************************************************************

  Copyright (c) 2007 AOL, LLC.  All rights reserved.
  This software contains valuable confidential and proprietary
  information of AOL, LLC. and is subject to applicable licensing
  agreements.  Unauthorized reproduction, transmission or
  distribution of this file and its contents is a violation of
  applicable laws.

                      A O L    C O N F I D E N T I A L

***************************************************************************/
/***************************************************************************

 File Name:   aolFontToolbar.js

****************************************************************************
C O P Y R I G H T   A N D   C O N F I D E N T I A L I T Y   N O T I C E
****************************************************************************

  Copyright (c) 2007 AOL, LLC.  All rights reserved.
  This software contains valuable confidential and proprietary
  information of AOL, LLC. and is subject to applicable licensing
  agreements.  Unauthorized reproduction, transmission or
  distribution of this file and its contents is a violation of
  applicable laws.

                      A O L    C O N F I D E N T I A L

***************************************************************************/

function component (_gadget)
{
    this.persistToDictionary       = true;
    this.expressionsHandlerFunc    = null;
    this.expressionsHandlerContext = null;
    this.g_lastState               = -1;
    this.wellKnownFonts            = null;
    this.fontMenuLoaded            = false;
}
component.prototype.getString = function(name)
{
    try
    {
        return appUtils.getString("ee://aol/boxelyToolkit", name);
    }
    catch(e)
    {
        return null;
    }
}
component.prototype.createDictionary = function()
{
    var dictionary = null;
    try
    {
        dictionary = shell.serviceManager.basics.dictionary;
    }
    catch (err)
    {
    }
    return dictionary
}
component.prototype.registerExpressionsHandler = function(expressionsHandlerContext, expressionsHandlerFunc)
{
    this.expressionsHandlerFunc    = expressionsHandlerFunc;
    this.expressionsHandlerContext = expressionsHandlerContext;
    var changeSmileysSeparator = this._gadget.getPartById("changeSmileysSeparator");
    if (changeSmileysSeparator)
    {
        changeSmileysSeparator.collapsed = (this.expressionsHandlerFunc) ? false : true;
    }
    var changeSmileys = this._gadget.getPartById("changeSmileys");
    if (changeSmileys)
    {
        changeSmileys.collapsed = (this.expressionsHandlerFunc) ? false : true;
    }
}
component.prototype.setAttributesRecursive = function(box, key, value)
{
    var availableTest = key + "Support";
    if (box)
    {
        if("true" == box.getAttribute(availableTest))
        {
            box.setAttribute(key, value);
        }
        var b = box.firstChild;
        while (b)
        {
            this.setAttributesRecursive(b, key, value);
            b = b.nextSibling;
        }
    }
}
component.prototype.animate = function(toolbar, key, value, key2, value2)
{
    this.setAttributesRecursive(toolbar, key, value);
    if ( null != key2)
        this.setAttributesRecursive(toolbar, key2, value2);
}
component.prototype.resetShowButtonsForFullyInitializedToolbar = function()
{
    this.g_lastState = -1;
}
component.prototype.toolbarShowButtons = function(toolbar, state, attribute)
{
    if (this.g_lastState != state)
    {
        switch (state)
        {
            case 3:
                toolbar.setAttribute("showParts", "0");
            case 0:
                animate(toolbar, "noIcons", false, "noLabels", false);
                break;
            case 1:
                animate(toolbar, "noIcons", false, "noLabels", true);
                break;
            case 2:
                animate(toolbar, "noLabels", false, "noIcons", true);
                break;
        }
        this.g_lastState = state;
    }
}
component.prototype.onHyperlinkMenuPopping = function()
{
    var menuItem = this._gadget.getPartById("hlMenuItem");
    if (menuItem)
    {
        var label = null;
        if (this.getEditableLinkElement() != null)
        {
            label = this.getString("menu.favorites.editHyperlink");
            if(label == null)
            {
                label = "Edit Hyperlink";
            }
            menuItem.setAttribute("editCommandType", "editHyperlink");
        }
        else
        {
            label = this.getString("menu.favorites.insertHyperlink");
            if(label == null)
            {
                label = "Insert Hyperlink";
            }
            menuItem.setAttribute("editCommandType", "addHyperlink");
        }
        menuItem.setAttribute("label", label);
    }
}
component.prototype.toolbarAdjustToShowParts = function(toolbar, attribute)
{
    var value = toolbar.getAttribute(attribute, true);
    if (("" != value) && (null != value))
    {
        this.toolbarShowButtons(toolbar, parseInt(value));
    }
}
component.prototype.onToolbarOnCreated = function(attribute)
{
    this.resetShowButtonsForFullyInitializedToolbar();
    this.toolbarAdjustToShowParts(this._gadget, attribute);
}
component.prototype.onToolbarAttributeSet = function()
{
    var event = shell.currentEvent;
    if (event)
    {
        if ("showParts"  == event.attributeName)
        {
            this.toolbarAdjustToShowParts(this._gadget, "showParts");
        }
    }
}
component.prototype.onPopContextMenu = function()
{
    var sizer = this._gadget.getPartById("sizerPanel");
    var boxEvent = shell.currentEvent;
    if ( boxEvent && sizer && sizer.opened == false) {
        sizer.setStyle( "left", boxEvent.frameX - this._gadget.frameX);
        sizer.setStyle( "top", boxEvent.frameY - this._gadget.frameY);
        sizer.opened = true;
    }
}
component.prototype.onMenuCommand = function()
{
    var boxEvent = shell.currentEvent;
    if (boxEvent && boxEvent.targetBox)
    {
        var attribName = boxEvent.targetBox.getAttribute("setAttribute");
        var attribValue = boxEvent.targetBox.getAttribute("setValue");
        if (attribName && attribValue && ("" != attribName))
        {
            this._gadget.setAttribute(attribName, attribValue);
            boxEvent.stopPropagation();
        }
    }
}
component.prototype.adjustPartsDisplay = function(show)
{
    var attrib = "showParts";
    if (!show)
    {
        attrib = "hideParts"
    }
    var text = this._gadget.getAttribute(attrib, true);
    if (text && ("" != text))
    {
        var re = new RegExp("([A-Za-z0-9_]+)[^A-Za-z0-9_]*", "ig");
        var found;
        while (null != (found = re.exec( text )))
        {
            var box = this._gadget.getPartById(found[1]);
            if (box)
            {
                box.collapsed = !show;
                box.hidden = !show;
                box.setAttribute("noOverflow", !show);
            }
            else
            {
                box = this._gadget.getPartById("justifyPopup");
                if ( box ) box = box.firstChild;
                while ( box )
                {
                    if ( found[1] == box.getAttribute( "hideShowId" ) )
                    {
                        box.collapsed = !show;
                        box.hidden = !show;
                    }
                    box = box.nextSibling;
                }
            }
        }
    }
}
component.prototype.loadFontMenu = function()
{
    var menuPopup = this._gadget.getPartById("fontFamilyMenu");
    if ( menuPopup )
    {
        var fontArray = new Array();
        var text = this._gadget.getAttribute("fontList");
        if (text && ("" != text)) fontArray = text.split(",");
        var allFontsSubMenu = this._gadget.getPartById( "allFontsSubMenu" );
        var allFontsPopup = this._gadget.getPartById( "allFontsPopup" );
        if ( 0 < fontArray.length )
        {
            if ( !this.wellKnownFonts ) this.wellKnownFonts = new Array();
            this.wellKnownFonts = this.wellKnownFonts.concat( fontArray );
            for ( var i in fontArray )
            {
                var menuItem = this.scene.createBox("aolMenuItem");
                menuItem.setAttribute("label", fontArray[i]);
                menuItem.setAttribute("fontFamily", fontArray[i]);
                menuItem.setAttribute("value", fontArray[i]);
                menuItem.setAttribute("editCommandType", "fontName");
                menuPopup.addContentChild( menuItem, menuPopup.getChildIndex(allFontsSubMenu) );
            }
        }
        this._gadget.setAttribute("fontList", "");
        if ( "true" == this._gadget.getAttribute("showFullFontList" ) )
        {
            var dict = appUtils.enumFonts();
            var basicsArray = dict.allKeys();
            var jsArray = new Array();
            for ( var i=0; i<basicsArray.count; i++ )
            {
                jsArray.push( basicsArray.getValue( i ) );
            }
            jsArray.sort();
            for ( i in jsArray )
            {
                var fontName = jsArray[i];
                if ( "@" != fontName.charAt(0) )
                {
                    var menuItem = this.scene.createBox("aolMenuItem");
                    menuItem.setAttribute("label", fontName);
                    menuItem.setAttribute("value", fontName);
                    menuItem.setAttribute("editCommandType", "fontName");
                    allFontsPopup.addContentChild( menuItem );
                }
            }
        }
        else
        {
            allFontsSubMenu.collapsed = true;
        }
        this.fontMenuLoaded = true;
    }
}
component.prototype.onFontbarCreated = function()
{
    this.adjustPartsDisplay(false);
    this.adjustPartsDisplay(true);
    this.onToolbarOnCreated('showParts');
}
component.prototype.onFontbarPresented = function()
{
    var editor = this.getRelatedEditor();
    if (editor && this._gadget.id && ("" != this._gadget.id))
    {
        var dict = this.createDictionary();
        if (dict)
        {
            dict.setValueForKey(this._gadget.id, "id");
            editor.sendMessage("attachFontbar", dict);
        }
    }
}
component.prototype.eventValueToAncestorAttribute = function(box, attributeName, value)
{
    while ( box )
    {
        var val = box.getAttribute(attributeName);
        if (val)
        {
            box.setAttribute(attributeName,  value);
            box = null;
        }
        else
        {
            box = box.parent;
        }
    }
}
component.prototype.onFontName = function()
{
    var targetBox = shell.currentEventTargetBox;
    if (targetBox)
    {
        this.eventValueToAncestorAttribute(targetBox, "fontName", targetBox.value);
    }
}
component.prototype.onFontSize = function()
{
    var targetBox = shell.currentEventTargetBox;
    if (targetBox)
    {
        this.eventValueToAncestorAttribute(targetBox, "fontSizeIndex", targetBox.value);
    }
}
component.prototype.getRelatedEditor = function()
{
    var relatedEditor = null;
    var editorId = this._gadget.getAttribute("relatedEditor", true);
    if (editorId && ("" != editorId))
    {
        if (this._gadget.gadgetParent)
        {
            relatedEditor = this._gadget.gadgetParent.getPartById(editorId);
        }
        else
        {
            relatedEditor = this.scene.getBoxById(editorId);
        }
    }
    return relatedEditor;
}
component.prototype.onFontbarAttributeSet = function()
{
    var boxEvent = shell.currentEvent;
    var theEditor = this.getRelatedEditor();
    var value = null;
    if (boxEvent.attributeName)
    {
        value = this._gadget.getAttribute(boxEvent.attributeName, true);
    }
    switch (boxEvent.attributeName)
    {
        case "showParts":
            this.adjustPartsDisplay(true);
            boxEvent = null;
            break;
        case "hideParts":
            this.adjustPartsDisplay(false);
            boxEvent = null;
            break;
        case "fontSizeIndex":
            if ( this.persistToDictionary && theEditor ) theEditor.persistEditorSetting( boxEvent.attributeName, value );
            var fontIndex = this._gadget.getPartById("fontSize");
            if (fontIndex)
            {
                fontIndex.setAttribute("cursorIndex", (parseInt(value,10) - 1).toString());
            }
            boxEvent = null;
            break;
        default:
            if ( this.persistToDictionary && theEditor )
            {
                if ( theEditor.persistEditorSetting( boxEvent.attributeName, value ) )
                {
                    boxEvent = null;
                }
            }
            else
            {
                boxEvent = null;
            }
            break;
    }
    if ( boxEvent )
    {
        this.onToolbarAttributeSet();
    }
}
component.prototype.onJustify = function()
{
    var targetBox = shell.currentEventTargetBox;
    if (targetBox)
    {
        this.eventValueToAncestorAttribute(targetBox, "textJustify", targetBox.value)
    }
}
component.prototype.smileyFromMenu = function(smileyMenu)
{
    var text = smileyMenu.getAttribute("label");
    text = text.replace(/>/g, "0x62");
    var image = smileyMenu.getAttribute("icon");
    if ( 0 == image.indexOf( "box:" ) )
    {
        image = "file://" + appUtils.boxURLToPath(image);
    }
    var re = new RegExp("[^ ]*", "ig");
    var found = re.exec(text);
    if (null != found)
    {
        re = new  RegExp("<[^>]*>", "ig");
        var found2 = re.exec(text);
        if (null != found2)
        {
            text = found2[0];
        }
        else
        {
            text = found[0];
        }
    }
    var imgTag = "<IMG SRC='" + image + "' ALT=\"" + text + "\" unselectable='on' hSpace='5' smiley='yes' >";
    var theEditor = this.getRelatedEditor();
    if ( theEditor )
    {
        theEditor.execCmd("insertHTML", imgTag);
    }
}
component.prototype.onSmiley = function()
{
    this.smileyFromMenu(shell.currentEventTargetBox);
}
component.prototype.insertSmiley = function(smileyIndex)
{
    var found = false;
    var name = "smiley" + smileyIndex;
    var smileyMenu = this._gadget.getPartById( name );
    if ( smileyMenu )
    {
        this.smileyFromMenu( smileyMenu );
        found = true;
    }
    return found;
}
component.prototype.handleColorButton = function(boxEvent, type)
{
    try
    {
        var leftSide = boxEvent.targetBox.getPartById( "textSampleArea" );
        if ( "_child" != boxEvent.targetBox.getAttribute( "popup" ) )
        {
            var part = boxEvent.targetBox.getPartById("colorSampleLayered");
            var color = part.getStyle("fill");
            this.onSetColor( type, boxEvent.targetBox );
        }
    }
    catch (e)
    {
    }
}
component.prototype.pickCustomColor = function(boxEvent)
{
    try
    {
        var button = boxEvent.targetBox.parent;
        while ( button && ("aolTextColorButton" != button.tag) )
        {
            button = button.parent;
        }
        var part = button.getPartById("colorSampleLayered");
        var color = part.getStyle("fill").intValue;
        if ( color > 0x01000000 )
        {
            color = color & 0x00ffffff;
        }
        else
        {
            color = 0x000ffffff;
        }
        color = appUtils.colorDialog(this.scene, color);
        if ( color > 0x01000000 )
        {
            var colorString = "#" + color.toString( 16 );
            part.setStyle("fill", colorString);
            this.onSetColor( button.getAttribute("editCommandType"), button );
        }
    }
    catch (e)
    {
    }
}
component.prototype.onMouseDown = function()
{
    this.loadFontMenu();
}
component.prototype.onFontbarClick = function()
{
    var boxEvent = shell.currentEvent;
    if (boxEvent)
    {
        var type = boxEvent.targetBox.getAttribute("editCommandType");
        if (!type || (""==type))
        {
            type = "none";
        }
        var handled = false;
        switch ( type )
        {
            case "fgColor":
            case "bkColor":
            case "fillColor":
                this.handleColorButton( boxEvent, type );
                break;
        }
    }
}
component.prototype.systemFontDialog = function()
{
    try
    {
        var theEditor = this.getRelatedEditor();
        var fontDictionary = appUtils.fontDialog(this.scene, theEditor.queryCmdValue("fontName"), 0);
        var keyList = fontDictionary.allKeys();
        var count   = keyList.count;
        for (var i = 0; i < count; ++i)
        {
            var key   = keyList.getValue(i);
            var value = fontDictionary.valueForKey(key);
            switch (key)
            {
                case "faceName":
                    theEditor.persistEditorSetting( "fontName", value );
                    break;
                case "pointSize":
                    var ieSize = 7;
                    if ( value <= 8 )
                    {
                        ieSize = 1;
                    }
                    else if ( value <= 10)
                    {
                        ieSize = 2;
                    }
                    else if ( value <= 12 )
                    {
                        ieSize = 3;
                    }
                    else if ( value <= 14 )
                    {
                        ieSize = 4
                    }
                    else if ( value <= 18 )
                    {
                        ieSize = 5;
                    }
                    else if ( value <= 24 )
                    {
                        ieSize = 6;
                    }
                    theEditor.persistEditorSetting( "fontSize", ieSize );
                    break;
                case "rgbColors":
                    var colorString = "#" + value.toString( 16 );
                    theEditor.persistEditorSetting( "fgColor", colorString );
                    break;
                case "isBold":
                    theEditor.persistEditorSetting( "bold", value );
                    break;
                case "isItalic":
                    theEditor.persistEditorSetting( "italic", value );
                    break;
                case "isUnderline":
                    theEditor.persistEditorSetting( "underline", value );
                    break;
            }
        }
    }
    catch (e)
    {
    }
}
component.prototype.getEditableLinkElement = function()
{
    var editor  = this.getRelatedEditor();
    var element = null;
    if (editor)
    {
        editor.mshtmlExtensions = true;
        var iHtml   = editor.dom;
        var rng     = iHtml.selection.createRange();
        element     = iHtml.elementFromPoint(rng.offsetLeft, rng.offsetTop);
        iHtml = null;
        rng   = null;
        if (element)
        {
            if (element.tagName != "a" && element.tagName != "A")
            {
                element = null;
            }
        }
    }
    return element;
}
component.prototype.editURL = function()
{
    if (this.getEditableLinkElement() != null)
    {
        this.editExistingURL();
    }
    else
    {
        this.addURL();
    }
}
component.prototype.editExistingURL = function()
{
    var theEditor   = this.getRelatedEditor();
    var dictionary  = this.createDictionary();
    if (dictionary)
    {
        var element = this.getEditableLinkElement();
        if (element == null)
        {
            return;
        }
        dictionary.setValueForKey(element.innerText, "description");
        dictionary.setValueForKey(element.getAttribute("href", 0), "href");
        var boxFile = "box://boxelyToolkit/content/dialog/editURL.box";
        var useSheet = this._gadget.getAttribute("useEditURLSheet");
        if (useSheet && useSheet == "true")
        {
            dictionary.setValueForKey("editURL", "dialogType");
            boxFile = "box://boxelyToolkit/content/dialog/sheetEditURL.box";
        }
        shell.openSceneAndWait(boxFile, this.scene, "editURL", dictionary);
        var anchorTag = null;
        try
        {
            anchorTag = dictionary.valueForKey("link");
        }
        catch(err)
        {
        }
        if (anchorTag && (anchorTag != ""))
        {
            element.outerHTML = anchorTag;
        }
    }
}
component.prototype.addURL = function()
{
    var theEditor   = this.getRelatedEditor();
    var dictionary  = this.createDictionary();
    var selection = theEditor.textSelection;
    if (selection && dictionary)
    {
        dictionary.setValueForKey(selection, "description");
    }
    var boxFile = "box://boxelyToolkit/content/dialog/editURL.box";
    var useSheet = this._gadget.getAttribute("useEditURLSheet");
    if (useSheet && useSheet == "true")
    {
        dictionary.setValueForKey("editURL", "dialogType");
        boxFile = "box://boxelyToolkit/content/dialog/sheetEditURL.box";
    }
    shell.openSceneAndWait(boxFile, this.scene, "editURL", dictionary);
    var anchorTag = null;
    if (dictionary)
    {
        try
        {
            anchorTag = dictionary.valueForKey("link");
        }
        catch(err)
        {
        }
    }
    if (anchorTag && (anchorTag != ""))
    {
        theEditor.execCmd("insertHTML", anchorTag);
    }
}
component.prototype.onFontbarCommand = function()
{
    var boxEvent = shell.currentEvent;
    var theEditor = this.getRelatedEditor();
    var type = boxEvent.targetBox.getAttribute("editCommandType");
    if (!type || ("" == type))
    {
        type = "none";
    }
    var handled = false;
    switch ( type )
    {
        case "fontName":
            this.onFontName();
            handled = true;
            break;
        case "font":
            this.onFontSize();
            handled = true;
            break;
        case "justify":
            this.onJustify();
            handled = true;
            break;
        case "smiley":
            this.onSmiley();
            handled = true;
            break;
        case "execCmd":
            var command = boxEvent.targetBox.getAttribute("execCmd");
            if ( command )
            {
                if (theEditor)
                    theEditor.execCmd( command );
            }
            handled = true;
            break;
        case "addHyperlink":
            this.addURL();
            break;
        case "editHyperlink":
            this.editExistingURL();
            break;
        case "systemFontDialog":
            if (theEditor)
                theEditor.openFontDialog();
            break;
        case "customColor":
            this.pickCustomColor(boxEvent);
            break;
        case "fgColor":
        case "bkColor":
        case "fillColor":
            type = "";
            break;
        case "expressions":
            try
            {
                if (this.expressionsHandlerFunc)
                {
                    if (this.expressionsHandlerContext)
                    {
                        this.expressionsHandlerFunc.call(this.expressionsHandlerContext);
                    }
                    else
                    {
                        this.expressionsHandlerFunc();
                    }
                }
            }
            catch (err)
            {
            }
            this._gadget.setAttribute("showExpressionChooser", "true");
            break;
    }
    if ( handled )
    {
        boxEvent.stopPropagation();
    }
}
component.prototype.onSetColor = function(attribute, box)
{
    try
    {
        var part = null;
        if ( box ) part = box.getPartById("colorSampleLayered");
        if ( null == part )
        {
            box = shell.currentEventTargetBox;
            part = box;
        }
        var fill = part.getStyle("fill");
        this.eventValueToAncestorAttribute(box, attribute, fill.stringValue);
    }
    catch (e)
    {
    }
}
component.prototype.setSmiley = function(index, imageName, altText, description)
{
    if ((0<=index) && (16>index))
    {
        var id = "smiley" + (index+1).toString();
        var smiley = this._gadget.getPartById(id);
        smiley.setAttribute("icon", imageName);
        var label = null;
        if ( description )
        {
            label = altText + " " + description;
        }
        else
        {
            label = altText;
        }
        smiley.setAttribute("label", label);
    }
}
component.prototype.onPopping = function()
{
    var theEditor = this.getRelatedEditor();
    if (theEditor) theEditor.updateFontbar( this._gadget );
}
component.prototype.setNonPersistantAttribute = function(name, value, redraw)
{
    this.persistToDictionary = false;
    this._gadget.setAttribute(name, value);
    this.persistToDictionary = true;
}
component.prototype.displayWellKnownFontsInTheirFace = function()
{
    var faceToUse = this._gadget.getAttribute( "fontDefault" );
    if ( this.wellKnownFonts )
    {
        var testFace = this._gadget.getAttribute( "fontName" );
        for (i in this.wellKnownFonts )
        {
            if ( !testFace.localeCompare( this.wellKnownFonts[i] ) )
            {
                faceToUse = testFace;
                break;
            }
        }
    }
    return faceToUse;
}
component.prototype.onFontMenuPopping = function()
{
    if ( !this.fontMenuLoaded )
    {
        var fontFamilyGadget = this._gadget.getPartById("fontFamily");
        var menuPopup = this._gadget.getPartById("fontFamilyMenu");
        if ( fontFamilyGadget && menuPopup )
        {
            this.loadFontMenu();
        }
    }
}
