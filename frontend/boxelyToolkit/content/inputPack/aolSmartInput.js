/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/inputPack/aolSmartInput.js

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

 File Name:   aolSmartInput.js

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
    this.customButtonHandlerFunc = null;
    this.customButtonHandlerContext = null;
    this.g_inputField = _gadget.getPartById("inputField");
}
component.prototype.setCustomButtonHandler = function(customButtonHandlerContext, customButtonHandlerFunc)
{
    this.customButtonHandlerFunc = customButtonHandlerFunc;
    this.customButtonHandlerContext = customButtonHandlerContext;
    if(this.customButtonHandlerFunc)
    {
        this._gadget.setAttribute("hideCustomButton", "false");
    }
    else
    {
        this._gadget.setAttribute("hideCustomButton", "true");
    }
}
component.prototype.attachStringLookupCallback = function(funcPtr, context, lookupType)
{
    this.g_inputField.attachStringLookupCallback(funcPtr, context, lookupType);
}
component.prototype.detachStringLookupCallback = function()
{
    this.g_inputField.detachStringLookupCallback();
}
component.prototype.setCaseSensitiveAutoComplete = function(caseSensitive)
{
    this.g_inputField.setCaseSensitiveAutoComplete(caseSensitive);
}
component.prototype.createAutoCompleteMatchItem = function(displayText, value)
{
    return this.g_inputField.createAutoCompleteMatchItem(displayText, value);
}
component.prototype.showUnFocusedText = function()
{
    var unfocusedDisplay = this._gadget.getPartById("unfocusedTextDisplay");
    unfocusedDisplay.collapsed = false;
}
component.prototype.removeUnFocusedText = function()
{
    var unfocusedDisplay = this._gadget.getPartById("unfocusedTextDisplay");
    unfocusedDisplay.collapsed=true;
}
component.prototype.inputBlurred = function()
{
    if(this.g_inputField.value == "")
    {
        this.showUnFocusedText();
    }
}
component.prototype.inputFocused = function()
{
    this.removeUnFocusedText();
}
component.prototype.clearText = function()
{
    var inputField = this._gadget.getPartById("inputField");
    inputField.value = "";
    inputField.focus();
}
component.prototype.inputAttributeSet = function()
{
    var curEvent = shell.currentEvent;
    if(curEvent.attributeName == "value")
    {
        var inputField = curEvent.targetBox;
        if(inputField.value == "")
        {
            if(!inputField.focused && !this._gadget.focused)
            {
                this.showUnFocusedText();
            }
        }
        else
        {
            this.removeUnFocusedText();
        }
    }
}
component.prototype.onCustomCommand = function()
{
    var inputLabel = this._gadget.getAttribute("value");
    try
    {
        if(this.customButtonHandlerFunc)
        {
            if(this.customButtonHandlerContext)
            {
                this.customButtonHandlerFunc.call(this.customButtonHandlerContext, inputLabel);
            }
            else
            {
                this.customButtonHandlerFunc(inputLabel);
            }
        }
    }
    catch (err)
    {
    }
}
