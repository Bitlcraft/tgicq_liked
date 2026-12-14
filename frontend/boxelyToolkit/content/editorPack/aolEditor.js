/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/editorPack/aolEditor.js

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

 File Name:   aolEditor.js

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
    this.defaultFontSizes = new Array();
    this.defaultFontSizes.push( "xx-small" );
    this.defaultFontSizes.push( "x-small" );
    this.defaultFontSizes.push( "small" );
    this.defaultFontSizes.push( "medium" );
    this.defaultFontSizes.push( "large" );
    this.defaultFontSizes.push( "x-large" );
    this.defaultFontSizes.push( "xx-large" );
    this.g_FontToolBars = new Array();
    this.g_EditPersistDictionary = shell.serviceManager.basics.dictionary;
    this.g_initialized = false;
}
component.prototype.getRelatedFontbar = function(index)
{
    var relatedFontBar = null;
    if (index < this.g_FontToolBars.length)
    {
        var fontBarId = this.g_FontToolBars[index];
        if (fontBarId && ("" != fontBarId))
        {
            if (this._gadget.gadgetParent)
            {
                relatedFontBar = this._gadget.gadgetParent.getPartById(fontBarId);
            }
            else
            {
                relatedFontBar = this.scene.getBoxById(fontBarId);
            }
        }
    }
    return relatedFontBar;
}
component.prototype.initializeEditorIfNeeded = function()
{
    var oldMshtmlExtensions = this._gadget.mshtmlExtensions;
    this._gadget.mshtmlExtensions = true;
    var dom = this._gadget.dom;
    if (dom && dom.body && (this.g_initialized==false))
    {
        dom.body.style.fontFamily = this._gadget.getAttribute("defaultFontName");
        dom.body.style.color="black";
        try
        {
            dom.body.style.fontSize = this.defaultFontSizes[ parseInt(this._gadget.getAttribute("defaultFontSizeIndex")) -1 ];
        }
        catch (e)
        {
            dom.body.style.fontSize = "medium";
        }
        dom.body.style.backgroundColor = "transparent";
        dom.body.leftMargin = this._gadget.getStyle("marginLeft").stringValue;
        dom.body.topMargin = this._gadget.getStyle("marginTop").stringValue;
        dom.body.rightMargin = this._gadget.getStyle("marginRight").stringValue;
        dom.body.bottomMargin = this._gadget.getStyle("marginBottom").stringValue;
        var minHeight = this._gadget.getAttribute("minEditorHeight");
        if (minHeight)
        {
            minHeight = parseInt(minHeight, 10);
        }
        else
        {
            minHeight = 0;
        }
        var maxHeight = this._gadget.getAttribute("maxEditorHeight");
        if ( maxHeight )
        {
            maxHeight = parseInt(maxHeight, 10);
        }
        else
        {
            maxHeight = 0;
        }
        this.g_initialized = true;
    }
    dom = null;
    this._gadget.mshtmlExtensions = oldMshtmlExtensions;
}
component.prototype.hideOrShowScrollbarIfNeedeed = function(currentHeight)
{
    var wantSceneLayout = false;
    var curScroll = this._gadget.getStyle("overflow");
    var maxHeight = this._gadget.getAttribute("maxEditorHeight" );
    if ( maxHeight )
        maxHeight = parseInt(maxHeight, 10);
    else
        maxHeight = 0;
    if ("scroll" != curScroll.stringValue)
    {
        if (currentHeight >= maxHeight)
        {
            this._gadget.setStyle("overflow", "scroll");
        }
    }
    else
    {
        if (currentHeight < maxHeight)
        {
            this._gadget.setStyle("overflow", "none");
        }
    }
}
component.prototype.onHeightMayHaveChanged = function()
{
    var wasInitialized = this.g_initialized;
    this.initializeEditorIfNeeded();
    var minHeight = this._gadget.getAttribute("minEditorHeight");
    if (minHeight)
    {
        minHeight = parseInt(minHeight, 10);
    }
    else
    {
        minHeight = 0;
    }
    var maxHeight = this._gadget.getAttribute("maxEditorHeight");
    if (maxHeight)
    {
        maxHeight = parseInt(maxHeight, 10);
    }
    else
    {
        maxHeight = 0;
    }
    if (minHeight < maxHeight)
    {
        var height = this._gadget.scrollHeight;
        if (height < minHeight)
        {
            height = minHeight;
        }
        else if (height > maxHeight)
        {
            height = maxHeight;
        }
        var lastSetHeight = this._gadget.getAttribute("desiredHeight");
        if (lastSetHeight == null)
        {
            lastSetHeight = 0;
        }
        if (0 == lastSetHeight)
        {
            lastSetHeight = this._gadget.boxHeight;
        }
        var wantSceneLayout = false;
        if (lastSetHeight != height)
        {
            this.hideOrShowScrollbarIfNeedeed(height);
            if (this._gadget.focused)
            {
                this._gadget.setAttribute("desiredHeight", height.toString());
            }
            else
            {
                this._gadget.setStyle("height", height.toString());
                this._gadget.setStyle("minHeight", height.toString());
            }
        }
        if (wantSceneLayout)
        {
            this.scene.layout();
        }
    }
}
component.prototype.updateFontbar = function(fontbar)
{
    var fontbar;
    if (null != fontbar)
    {
        var value = this._gadget.queryCmdValue("bold");
        if (value != fontbar.getAttribute("bold"))
        {
            fontbar.setNonPersistantAttribute("bold", value, false);
        }
        value = this._gadget.queryCmdValue("italic");
        if (value != fontbar.getAttribute("italic"))
        {
            fontbar.setNonPersistantAttribute("italic", value, false);
        }
        value = this._gadget.queryCmdValue("underline");
        if (value != fontbar.getAttribute("underline"))
        {
            fontbar.setNonPersistantAttribute("underline", value, false);
        }
        value = this._gadget.queryCmdValue("fontName");
        if (value != null && value != fontbar.getAttribute("fontName"))
        {
            fontbar.setNonPersistantAttribute("fontName", value, false);
        }
        value = this._gadget.queryCmdValue("fontSize");
        if (value != null && value != fontbar.getAttribute("fontSizeIndex"))
        {
            fontbar.setNonPersistantAttribute("fontSizeIndex", value, false);
        }
    }
}
component.prototype.onEditorSelectionChanged = function()
{
    var index = 0;
    var fontbar;
    if (this._gadget.focused)
    {
        while (null != (fontbar = this.getRelatedFontbar(index)))
        {
            index++;
            this.updateFontbar( fontbar );
        }
    }
    this.onHeightMayHaveChanged();
}
component.prototype.setFontChangeToFontbar = function( name, newValue, persist )
{
    var index = 0;
    var fontbar;
        while (null != (fontbar = this.getRelatedFontbar(index)))
        {
            index++;
            if ( persist )
            {
                fontbar.setAttribute(name, newValue);
            }
            else
            {
                fontbar.setNonPersistantAttribute( name, newValue, false);
            }
        }
    this.onHeightMayHaveChanged();
}
component.prototype.onEditorMessage = function()
{
    var boxEvent = shell.currentEvent;
    if ("attachFontbar" == boxEvent.message)
    {
        var params = boxEvent.paramsDictionary;
        if (params)
        {
            var id = params.valueForKey("id");
            if (id != null)
            {
                var next = this.g_FontToolBars.length;
                this.g_FontToolBars[next] = id;
            }
        }
    }
    else if ("clear" == boxEvent.message)
    {
        clearContent();
    }
    this.onHeightMayHaveChanged();
}
component.prototype.onOnEditorCreated = function()
{
    this.onHeightMayHaveChanged();
}
component.prototype.onEditorLastFrame = function()
{
    var desiredHeight = this._gadget.getAttribute("desiredHeight");
    if ( desiredHeight )
    {
        desiredHeight = parseInt(desiredHeight, 10);
    }
    else
    {
        desiredHeight = 0;
    }
    if (0 < desiredHeight)
    {
        var delta = desiredHeight - this._gadget.height;
        if (Math.abs(delta) > 4)
        {
            delta = Math.round(delta /2);
        }
        if (0 != delta)
        {
            desiredHeight = this._gadget.height + delta;
            this._gadget.setStyle("height", desiredHeight.toString());
            this._gadget.setStyle("minHeight", desiredHeight.toString());
            this.scene.layout();
        }
        else
        {
            this._gadget.removeAttribute("desiredHeight", "true");
        }
    }
    else
    {
        this._gadget.removeAttribute("desiredHeight", "true");
    }
}
component.prototype.setEditorFGColor = function( color )
{
    if ( "#" == color.charAt(0) )
    {
        var charPos = color.length - 2;
        var colorNumber = parseInt( color.substr( charPos, 2 ), 16);
        charPos -= 2;
        colorNumber = colorNumber * 256;
        colorNumber += parseInt( color.substr( charPos, 2 ), 16);
        charPos -= 2;
        colorNumber = colorNumber * 256;
        colorNumber += parseInt( color.substr( charPos, 2 ), 16);
        this._gadget.execCmd("foreColor", colorNumber);
    }
    else if ( color )
    {
        this._gadget.execCmd("foreColor", color);
    }
}
component.prototype.internalEditorSetting = function(setting, value)
{
    var settingHandled = true;
    if ( "true" == value )
    {
        value = 1;
    }
    else if ( "false" == value )
    {
        value = 0;
    }
    switch(setting)
    {
        case "bold":
            if (value != this._gadget.queryCmdValue("bold"))
                this._gadget.execCmd("bold");
            break;
        case "italic":
            if (value != this._gadget.queryCmdValue("italic"))
                this._gadget.execCmd("italic");
            break;
        case "underline":
            if (value != this._gadget.queryCmdValue("underline"))
                this._gadget.execCmd("underline");
            break;
        case "foreColor":
        case "fgColor":     
            if (value != this._gadget.queryCmdValue("foreColor"))
                this.setEditorFGColor(value);
            break;
        case "backColor":
        case "bkColor":     
            if (value != this._gadget.queryCmdValue("backColor"))
            {
                if ( "none" == value )
                {
                    var tempBold = this._gadget.queryCmdValue("bold");
                    var tempItalic = this._gadget.queryCmdValue("italic");
                    var tempUnderline = this._gadget.queryCmdValue("underline");
                    var tempFontname = this._gadget.queryCmdValue("fontName");
                    var tempFontsize = this._gadget.queryCmdValue("fontSize");
                    var tempForeColor = this._gadget.queryCmdValue("foreColor");
                    this._gadget.execCmd("removeFormat");
                    try
                    {
                        this.g_EditPersistDictionary.removeValueForKey(setting);
                    }
                    catch (e)
                    {   
                    }
                    settingHandled = false;
                    if ( tempBold ) this._gadget.execCmd("bold");
                    if ( tempItalic ) this._gadget.execCmd("italic");
                    if ( tempUnderline ) this._gadget.execCmd("underline");
                    this._gadget.execCmd("fontName", tempFontname);
                    this._gadget.execCmd("fontSize", tempFontsize);
                    this._gadget.execCmd("foreColor", tempForeColor);
                }
                else
                {
                    this._gadget.execCmd("backColor", value);
                }
            }
            break;
        case "background":
        case "fillColor":
            if (value != this._gadget.queryCmdValue("background"))
                this._gadget.execCmd("background", value);
            break;
        case "textJustify":
            var intVal = 0;
            if ( value ) intVal = parseInt( value );
            switch (intVal)
            {
                case 0:
                    this._gadget.execCmd("justifyLeft");
                    break;
                case 1:
                    this._gadget.execCmd("justifyCenter");
                    break;
                case 2:
                    this._gadget.execCmd("justifyRight");
                    break;
            }
            break;
        case "fontName":
            if (value != this._gadget.queryCmdValue("fontName"))
                this._gadget.execCmd("fontName", value);
            break;
        case "fontSize":
        case "fontSizeIndex":   
            var intVal = 0;
            if ( value ) intVal = parseInt(value);
            if (intVal != this._gadget.queryCmdValue("fontSize"))
                this._gadget.execCmd("fontSize", intVal);
            break;
        default:
            settingHandled = false;
    }
    return settingHandled;
}
component.prototype.persistEditorSetting = function(setting, value)
{
    var retVal = this.internalEditorSetting( setting, value );
    if ( retVal && this.g_EditPersistDictionary)
    {
        this.g_EditPersistDictionary.setValueForKey(value, setting);
    }
}
component.prototype.applyStylesToSelection = function()
{
    if (this.g_EditPersistDictionary)
    {
        var keyList = this.g_EditPersistDictionary.allKeys();
        var count   = keyList.count;
        for (var i = 0; i < count; ++i)
        {
            var key   = keyList.getValue(i);
            var value = this.g_EditPersistDictionary.valueForKey(key);
            this.internalEditorSetting(key, value);
        }
    }
}
component.prototype.clearContent = function()
{
    var minHeight = this._gadget.getAttribute("minEditorHeight");
    if ( minHeight )
        minHeight = parseInt(minHeight, 10);
    else
        minHeight = 0;
    if ( 0 < minHeight )
    {
        this._gadget.setStyle("overflow", "none");
    }
    this._gadget.text = "";
    var oldMshtmlExtensions = this._gadget.mshtmlExtensions;
    this._gadget.mshtmlExtensions = true;
    var dom = this._gadget.dom;
    if (dom && dom.body)
    {
        dom.body.style.fontFamily = this._gadget.getAttribute("defaultFontName");
        try
        {
            dom.body.style.fontSize = this.defaultFontSizes[ parseInt(this._gadget.getAttribute("defaultFontSizeIndex")) -1 ];
        }
        catch (e)
        {
            dom.body.style.fontSize = this.defaultFontSizes[3];
        }
        dom.body.style.backgroundColor = "transparent";
        dom.body.style.fontStyle = "normal";
        dom.body.leftMargin = this._gadget.getStyle("marginLeft").stringValue;
        dom.body.topMargin = this._gadget.getStyle("marginTop").stringValue;
        dom.body.rightMargin = this._gadget.getStyle("marginRight").stringValue;
        dom.body.bottomMargin = this._gadget.getStyle("marginBottom").stringValue;
    }
    dom = null;
    this._gadget.mshtmlExtensions = oldMshtmlExtensions;
    this.applyStylesToSelection();
}
component.prototype.onCommand = function(aAction)
{
    var event = shell.currentEvent;
    if (event && aAction)
    {
        this._gadget.execCmd(aAction);
        event.stopPropagation();
    }
}
component.prototype.openFontDialog = function()
{
    var lastFont = this._gadget.queryCmdValue("fontName");
    var lastBold = this._gadget.queryCmdValue("bold");
    var lastItallic = this._gadget.queryCmdValue("italic");
    var lastUnderline = this._gadget.queryCmdValue("underline");
    var lastFontSize = this._gadget.queryCmdValue("fontSize");
    var lastForeColor = this._gadget.queryCmdValue("foreColor");
    this._gadget.execCmd("fontDialog");
    var temp;
    temp = this._gadget.queryCmdValue("fontName");
    if ( temp != lastFont )
    {
        this.setFontChangeToFontbar( "fontName", temp, true  );
    }
    else
    {
        this.setFontChangeToFontbar( "fontName", " ", false  );
        this.setFontChangeToFontbar( "fontName", temp, false  );
    }
    temp = this._gadget.queryCmdValue("bold");
    if ( temp != lastBold ) this.setFontChangeToFontbar( "bold", temp, true  );
    temp = this._gadget.queryCmdValue("italic");
    if ( temp != lastItallic ) this.setFontChangeToFontbar( "italic", temp, true  );
    temp = this._gadget.queryCmdValue("underline");
    if ( temp != lastUnderline ) this.setFontChangeToFontbar( "underline", temp, true  );
    temp = this._gadget.queryCmdValue("fontSize");
    if ( temp != lastFontSize ) this.setFontChangeToFontbar( "fontSize", temp, true  );
    temp = this._gadget.queryCmdValue("foreColor");
    if ( temp != lastForeColor ) this.setFontChangeToFontbar( "fgColor", temp, true  );
}
component.prototype.onOpenFontDialogKey = function()
{
    var event = shell.currentEvent;
    if (event)
    {
        this._gadget.openFontDialog();
        event.stopPropagation();
    }
}
component.prototype.onInsertSmiley = function(smileyNumber)
{
    var fontBar = null;
    var supported = this._gadget.getAttribute( "smileyKeySupportingBar" );
    if ( supported && (""!=supported) )
    {
        fontBar = this.scene.getBoxById(supported);
        if ( !fontBar && this._gadget.gadgetParent ) fontBar = this._gadget.gadgetParent.getPartById(supported);
        if ( fontBar )
        {
            if ( fontBar.insertSmiley( smileyNumber ) )
            {
                var boxEvent = shell.currentEvent;
                if (boxEvent) 
                    boxEvent.stopPropagation();
            }
        }
    }
}
