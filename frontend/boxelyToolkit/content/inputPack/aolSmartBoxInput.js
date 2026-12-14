/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/inputPack/aolSmartBoxInput.js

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

 File Name:   aolSmartBoxInput.js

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
    this.callbackFunction = null;
    this.callbackContext = null;
    this.lookupType = 0; 
    this.smartbox = null;
    this.autoCompleteTimer = null;
    this.scriptLoaded = false;
}
component.prototype.onContextMenu = function()
{
    if (!this.scriptLoaded)
        this.scriptLoaded = this._gadget.importScript("box://boxelyToolkit/content/core/inputContext.js", "jscript");
    var inputContext = this._gadget.scene.getBoxById("_inputContext");
    if (inputContext == null)
        this.initContentMenu();
    else
        this.setUpdateValues(inputContext);
}
component.prototype.boxDestroyed = function()
{
    this._gadget.invalidateTimer();
    this.detachStringLookupCallback();
}
component.prototype.callThroughOptionalContext = function(text, all)
{
    var result = null;
    if ( null != this.callbackFunction )
    {
        var context = this.callbackContext;
        if ( null == context ) context = this;
        result = this.callbackFunction.call( context, text , all);
    }
    return result;
}
component.prototype.onUpdate = function()
{
    var smartBoxAttr = this._gadget.getAttribute("smartBox");
    if (smartBoxAttr == "" || smartBoxAttr == null)
    {
        this._gadget.invalidateTimer();
        this.autoCompleteTimer = shell.serviceManager.basics.timer;
        var delay = 0;
        try
        {
            delay = parseInt(this._gadget.getAttribute("autoCompleteDelayMs"));
        }
        catch (err)
        {
        }
        if(delay < 0)
        {
            delay = 0;
        }
        this.autoCompleteTimer.setForOffset(this._gadget, "updateSmartBoxMatches", delay);
    }
    else
    {
        this._gadget.updateSmartBoxMatches();
    }
}
component.prototype.updateSmartBoxMatches = function()
{
    this._gadget.invalidateTimer();
    var smartBoxId = this._gadget.getAttribute("smartBoxId");
    if (smartBoxId != "" && smartBoxId != null)
    {
        var text = this.GetEditPartInputText();
        if (text != "")
        {
            try
            {
                var matches = this.callThroughOptionalContext( text , false);
                var doInsert = false;
                var isJS = this.isJSArray(matches);
                var firstMatch;
                if(isJS)
                {
                    firstMatch = matches[0];
                    doInsert = (matches && (matches.length > 0)) && ( !(firstMatch == text && matches.length == 1)) ;
                }
                else
                {
                    firstMatch = matches.valueAtIndex(0);
                    doInsert = (matches && (matches.count > 0)) && ( !(firstMatch == text && matches.count == 1) );
                }
                if ( doInsert && this.smartbox)
                {
                    this.smartbox.insertItems(matches, this.lookupType, isJS);
                    var smartBoxAttr = this._gadget.getAttribute("smartBox");
                    if (smartBoxAttr == "" || smartBoxAttr == null)
                    {
                        this._gadget.setAttribute("smartBox", smartBoxId);
                    }
                    if (firstMatch.toLowerCase() != text.toLowerCase())
                    {
                       this.smartbox.onUpdate();
                    }
                }
                else
                {
                    this._gadget.removeAttribute("smartBox", "true");
                }
            } catch (er)
            {
            }
        }
        else
        {
            this._gadget.removeAttribute("smartBox", "true");
        }
    }
}
component.prototype.RTrim = function(str)
{
    var whitespace = new String(" \t\n\r");
    var s = new String(str);
    if (whitespace.indexOf(str.charAt(str.length-1)) >= 0)
    {
        var n = str.length - 1;
        while ((n >= 0) && (whitespace.indexOf(str.charAt(n)) >= 0))
        {
            n--; 
            s = str.substring(0, n+1);
        }
    }
    return s;
}
component.prototype.LTrim = function(str)
{
    var whitespace = new String(" \t\n\r");
    var s = new String(str);
    if (whitespace.indexOf(str.charAt(0)) >= 0)
    {
        var pos=0, m = str.length;
        while ((pos < m) && (whitespace.indexOf(str.charAt(pos)) >= 0))
        {
            pos++; 
            s = str.substring(pos, m);
        }
    }
    return s;
}
component.prototype.Trim = function(s)
{
    var trimmed = "";    
    if (s)
    {
        trimmed = this.RTrim(this.LTrim(s));
    }
    return trimmed;
}
component.prototype.isJSArray = function(obj)
{
    try
    {
        return (obj.constructor.toString().indexOf("Array") >= 0);
    }
    catch (err)
    {
        return false;
    }
    return false;
}
component.prototype.invalidateTimer = function(s)
{
    if(this.autoCompleteTimer)
    {
        this.autoCompleteTimer.cancel();
        this.autoCompleteTimer = null;
    }
}
component.prototype.attachStringLookupCallback = function(callbackFunction, callbackContext, lookupType)
{
    this.callbackFunction = callbackFunction;
    this.callbackContext = callbackContext;
    if(lookupType != null)
    {
        this.lookupType = lookupType;
    }
    else
    {
        this.lookupType = 0;
    }
    this.smartbox = this._gadget.getSmartBox();
    this._gadget.setRelatedPopupBox(this.smartbox);
    if ( this.smartbox )
    {
        this.smartbox.attachInputBox( this._gadget );
    }
}
component.prototype.detachStringLookupCallback = function()
{
    this.callbackFunction = null;
    this.callbackContext = null;
    if ( this.smartbox )
    {
        this.smartbox.detachInputBox();
        this.smartbox = null;
        this._gadget.setRelatedPopupBox(null);
    }
}
component.prototype.createAutoCompleteMatchItem = function(displayText, value)
{
    var matchItem = new function()
    {
        this.displayText = displayText;
        this.value = value;
    }
    return matchItem;
}
component.prototype.getSmartBox = function()
{
    var smartBoxId = this._gadget.getAttribute("smartBoxId");
    var smartBox = this.scene.getBoxById( smartBoxId );
    if ( (null==smartBox) && this._gadget.gadgetParent)
    {
        var gadgetToSearch = this._gadget.gadgetParent;
        if(this._gadget.gadgetParent.tag == "aolSmartInput")
        {
            gadgetToSearch = this._gadget.gadgetParent.gadgetParent;
        }
        if(gadgetToSearch)
        {
            smartBox = gadgetToSearch.getPartById(smartBoxId);
        }
    }
    return smartBox;
}
component.prototype.setCaseSensitiveAutoComplete = function(caseSensitive)
{
    if ( null == this.smartbox )
    {
        this.attachStringLookupCallback( null, null );
    }
    if ( this.smartbox )
    {
        this.smartbox.setCaseSensitiveAutoComplete( caseSensitive );
    }
}
component.prototype.inputExpand = function()
{
    if (this._gadget)
    {
        var collapseHeight = this._gadget.getAttribute("collapseHeight");
        if (collapseHeight == 0 || collapseHeight == null )
            this._gadget.setAttribute("collapseHeight", this._gadget.contentHeight);
        this._gadget.setAttribute("expandOverflow", "true");
    }
}
component.prototype.inputCollapse = function()
{
    if (this._gadget)
        this._gadget.removeAttribute("expandOverflow", "true");
}
component.prototype.onExpandableAttributeSet = function()
{
    var event = shell.currentEvent;
    if (event)
    {
        if (event.attributeName == "expandable")
        {
            var targetBox = event.targetBox;
            if (targetBox)
            {
                var expandable = targetBox.getAttribute("expandable");
                var multiline = targetBox.getAttribute("multiline");
                if (expandable && (expandable != multiline))
                {
                    targetBox.setAttribute("multiline", expandable);
                    targetBox.setAttribute("vscrollable", expandable);
                    targetBox.setAttribute("vscrollbar", expandable);
                    targetBox.setAttribute("wordwrap", expandable);
                }
            }
        }
        else if (event.attributeName == "value")
        {
            var val = this._gadget.value;
            if (val == "" || val == null)
            {
                this._gadget.removeAttribute("smartBox", "true");
            }
        }
    }
}
component.prototype.popSmartBox = function(text, all)
{
    if(this.smartbox)
    {
        var smartBoxId = this._gadget.getAttribute("smartBoxId");
        var matches = this.callThroughOptionalContext( text, all );
        var doInsert = false;
        var isJS = this.isJSArray(matches);
        if(isJS)
        {
            doInsert = (matches && (matches.length > 0)) ;
        }
        else
        {
            doInsert = (matches && (matches.count > 0));
        }
        if ( doInsert )
        {
            this.smartbox.insertItems(matches, this.lookupType, isJS);
            this._gadget.setAttribute("smartBox", smartBoxId);
        }
    }
}
component.prototype.getIndexOf = function(inString, inChar, startIndex)
{
    var index = -1;
    var len = inString.length;
    var comment = false;
    while (startIndex < len)
    {
        var theCharacter = inString.charAt(startIndex);
        if (!comment && (theCharacter == '<'))
        {
            comment = true;
        }
        else if (comment && (theCharacter == '>'))
        {
            comment = false;
        }
        else if (!comment && theCharacter == inChar)
        {
            index = startIndex;
            break;
        }
        ++startIndex;
    }
    return index;
}
component.prototype.getLastIndexOf = function(inString, inChar, startIndex)
{
    var index = -1;
    var comment = false;
    while (startIndex >= 0)
    {
        var theCharacter = inString.charAt(startIndex);
        if (!comment && (theCharacter == '>'))
        {
            comment = true;
        }
        else if (comment && (theCharacter == '<'))
        {
            comment = false;
        }
        else if (!comment && theCharacter == inChar)
        {
            index = startIndex;
            break;
        }
        --startIndex;
    }
    return index;
}
component.prototype.GetInputTokenLength = function(prePart)
{
    var len = prePart.length;
    if (len > 0)
    {
        var sepIndex = 0;
        var sepChar  = this._gadget.getAttribute("smartboxSeparator");
        if (sepChar)
        {
            sepIndex = this.getLastIndexOf(prePart, sepChar, len);
        }
        if (sepIndex >= 0)
        {
            prePart = prePart.substring(sepIndex + 1,len);
        }
        prePart = this.LTrim(prePart);
        return prePart.length;
    }
}
component.prototype.GetPrePartInputText = function()
{
    var textPart = "";
    var sepChar = this._gadget.getAttribute("smartboxSeparator");
    if (sepChar != "" && sepChar != null)
    {
        textPart = this._gadget.getAttribute("value");
        if (textPart == null)
        {
            textPart = "";
        }
        if (String(textPart).indexOf(sepChar) > -1)
        {
            var selStartIndex = this._gadget.selectionStart;
            if (selStartIndex >= 0)
            {
                textPart = String(textPart).substring(0, selStartIndex);
            }
        }
    }
    return textPart;
}
component.prototype.GetPostPartInputText = function()
{
    var textPart = "";
    var sepChar = this._gadget.getAttribute("smartboxSeparator");
    if (sepChar != "" && sepChar != null)
    {
        textPart = this._gadget.getAttribute("value");
        if (textPart == null)
        {
            textPart = "";
        }
        if (String(textPart).indexOf(sepChar) > -1)
        {
            var selStartIndex = this._gadget.selectionStart;
            if (selStartIndex >= 0)
            {
                var len = String(textPart).length;
                textPart = String(textPart).substring(selStartIndex, len);
            }
        }
        else
        {
            textPart = "";
        }
    }
    return textPart;
}
component.prototype.GetEditPartInputText = function()
{
    var textPart = this._gadget.getAttribute("value");
    if (textPart == null)
    {
        textPart = "";
    }
    var sepChar = this._gadget.getAttribute("smartboxSeparator");
    if (sepChar != "" && sepChar != null)
    {
        var selStartIndex = this._gadget.selectionStart;
        if (selStartIndex >= 0)
        {
            var len = String(textPart).length;
            var sepIndexAfter = this.getIndexOf(textPart, sepChar, selStartIndex);
            var sepIndexBefore = this.getLastIndexOf(textPart, sepChar, selStartIndex-1);
            sepIndexAfter = (sepIndexAfter >= 0) ? sepIndexAfter : len;
            sepIndexBefore = (sepIndexBefore >= 0) ? (sepIndexBefore+1) : 0;
            textPart = String(textPart).substring(sepIndexBefore, sepIndexAfter);
        }
    }
    textPart = this.LTrim(textPart);
    return textPart;
}
component.prototype.SetEditPartInputText = function(editText, selectNew, isAccepting, force)
{
    var selStartIndex = this._gadget.selectionStart;
    var selEndIndex   = this._gadget.selectionEnd;
    var selLength     = selEndIndex - selStartIndex;
    var prePart  = this.GetPrePartInputText();
    var postPart = this.GetPostPartInputText();
    var preLength = prePart.length;
    var postLength = postPart.length;
    var editLength = editText.length;
    var tokenLength = 0;
    if (this.Trim(this._gadget.getAttribute("value")) != "")
    {
        if (preLength)
        {
            tokenLength = this.GetInputTokenLength(String(prePart));
        }
        editText = String(editText).substring(tokenLength, editLength);
        var newLength = editText.length;
        var sepChar = this._gadget.getAttribute("smartboxSeparator");
        if (isAccepting && ((sepChar == "") || (sepChar == null)))
        {
            this._gadget.setSelection(preLength+newLength, preLength+newLength);
            return;
        }
        var appendChar = "";
        if (sepChar != "" && sepChar != null)
        {
            var autoSeparator = this._gadget.getAttribute("autoSeparator");
            if (autoSeparator == "true" && isAccepting && (postLength <= newLength))
            {
                var tempPreText = this.RTrim(prePart);
                if (tempPreText.charAt(tempPreText.length - 1) != sepChar)
                {
                    appendChar = sepChar;
                    newLength += 1;
                }
            }
            if (isAccepting && !force)
                editText = "";
        }
        if (force)
        {
            postPart = String(postPart).substring(selLength, postLength);
        }
        this._gadget.setAttribute("value", prePart + editText + postPart + appendChar);
        if (selectNew)
        {
            var newLength = editText.length;
            this._gadget.setSelection(selStartIndex, preLength+newLength);
        }
        else
        {
            this._gadget.setSelection(preLength+newLength, preLength+newLength);
        }
    }
}
component.prototype.OnDelete = function()
{
    var selStartIndex = this._gadget.selectionStart;
    var selEndIndex = this._gadget.selectionEnd;
    if (selEndIndex > selStartIndex)
    {
        var value = this._gadget.getAttribute("value"); 
        var length = value.length;
        var textA = value.substring(0, selStartIndex);
        var textB = value.substring(selEndIndex, length);
        this._gadget.setAttribute("value", textA+textB);
        this._gadget.setCaretPos(selStartIndex);
    }
    else
    {
    }
}
component.prototype.RemoveSelection = function()
{
    var selStartIndex = this._gadget.selectionStart;
    var selEndIndex = this._gadget.selectionEnd;
    if (selStartIndex == selEndIndex)
    {
        this._gadget.setSelection(selEndIndex, selEndIndex);
    }
    else if (selStartIndex >= 0)
    {
        var sepChar = this._gadget.getAttribute("smartboxSeparator");
        if (sepChar != "" && sepChar != null)
        {
            var value = this._gadget.getAttribute("value");
            var sepIndexAfter = this.getIndexOf(value, sepChar, selStartIndex);
            sepIndexAfter = (sepIndexAfter >= 0) ? sepIndexAfter : value.length;
            this._gadget.setSelection(sepIndexAfter, sepIndexAfter);
        }
    }
}
component.prototype.ReplaceCurrentToken = function(editText)
{
    var prePart = this.GetPrePartInputText();
    var postPart = this.GetPostPartInputText();
    var sepChar     = this._gadget.getAttribute("smartboxSeparator");
    var newLength   = editText.length;
    var prePartlen  = prePart.length;
    var preSepIndex = this.getLastIndexOf(String(prePart), sepChar, prePartlen);
    prePart         = (preSepIndex >= 0) ? String(prePart).substring(0, preSepIndex+1) : "";
    prePartlen      = prePart.length;
    var postPartlen  = postPart.length;
    var postSepIndex = this.getIndexOf(String(postPart), sepChar, 0);
    postPart         = (postSepIndex >= 0) ? String(postPart).substring(postSepIndex, postPartlen) : "";
    this._gadget.setAttribute("value", prePart + editText + postPart);
    this._gadget.setSelection(prePartlen+newLength, prePartlen+newLength);
}
