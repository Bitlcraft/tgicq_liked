/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/listPack/aolTreeControl.js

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

 File Name:   aolTreeControl.js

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
    this.g_finishCallBackFunc = null;
    this.g_finishCallBackContext = null;
    this.g_inputField = null;
    this.g_IsRenaming = false;
    this.g_IsDisabling = false;
    this.g_renamingStartTimer = null;
}
component.prototype.enableRenaming = function(finishCallBackFunction, finishCallBackContext)
{
    if(this.g_renamingStartTimer || this.g_IsRenaming)
    {
        return false;
    }
    if(finishCallBackFunction)
    {
        this.g_finishCallBackFunc = finishCallBackFunction;
        this.g_finishCallBackContext = finishCallBackContext;
    }
    this.g_IsRenaming = true;
    this.g_renamingStartTimer = shell.serviceManager.basics.timer;
    this.g_renamingStartTimer.setForOffset(this, "startRenaming", 10);
    return true;
}
component.prototype.saveRenaming = function()
{
    this.disableRenaming(true);
}
component.prototype.cancelRenaming = function()
{
    this.disableRenaming(false);
}
component.prototype.toggleExpanded = function()
{
    if(this._gadget.getAttribute("expanded") == "false")
    {
        this._gadget.setAttribute("expanded", "true");
        return;
    }
    this._gadget.setAttribute("expanded", "false");
}
component.prototype.getIcon = function()
{
    if(this._gadget.getAttribute("itemSelected") == "true")
    {
        return this._gadget.getAttribute("iconSelected");
    }
    return this._gadget.getAttribute("icon");
}
component.prototype.renamingBlurred = function()
{
    this.saveRenaming();
}
component.prototype.startRenaming = function()
{
    this.g_renamingStartTimer = null;
    this._gadget.setAttribute("focusMode", "normal");
    try
    {
        this._gadget.setAttribute("renaming", "true");
        this._gadget.setAttribute("stopPropagation", "true");
        this.g_inputField = this.scene.createBox("aolPromptInput");
        this.g_inputField.setAttribute("value", this._gadget.getAttribute("label"));
        this.g_inputField.setStyle("layer", "above");
        this.g_inputField.setStyle("flex", "0");
        this.g_inputField.addEventHandler("blur", "gadget:renamingBlurred()");
        var maxTextLength = this._gadget.getAttribute("maxInputChars");
        if(maxTextLength && maxTextLength != "")
        {
            this.g_inputField.setAttribute("maxlength", maxTextLength);
        }
        var inputWidth = this._gadget.getAttribute("inputWidth");
        if(!inputWidth || inputWidth == "")
        {
            inputWidth="100";
        }
        this.g_inputField.setStyle("minWidth", inputWidth);
        this.g_inputField.setStyle("width", inputWidth);
        this.g_inputField.setStyle("maxWidth", inputWidth);
        this._gadget.getPartById("labelBox").addChild(this.g_inputField, "descendantPart");
        this.scene.focusedBox = this.g_inputField; 
        var theTree = this.getSelectBoxParent();
        var index = theTree.getRowOfBox(this._gadget.parent);
		this.scene.layout();
        theTree.scrollToRow(index);
        return true;
    }
    catch (err)
    {
    }
    return false;
}
component.prototype.disableRenaming = function(saveInput)
{
    if(this.g_renamingStartTimer)
    {
        this.g_renamingStartTimer.cancel();
        this.g_renamingStartTimer = null;
        this.g_IsRenaming = false;
        return;
    }
    if(!this.g_IsRenaming || this.g_IsDisabling)
    {
        return;
    }
    this.g_IsDisabling = true;
    this._gadget.setAttribute("stopPropagation", "false");
    var value = "";
    try
    {
        value = this.g_inputField.getAttribute("value");
    }
    catch (err)
    {
    }
    if(saveInput == true)
    {
        if(value == "")
        {
            return;
        }
        this._gadget.setAttribute("label", value); 
    }
    else
    {
        value = this._gadget.getAttribute("label"); 
    }
    if(this.g_inputField)
    {
        this.g_inputField.setAttribute("value", "");
        this.g_inputField.removeEventHandler("blur", "gadget:renamingBlurred();");
        this._gadget.getPartById("labelBox").removeChild(this.g_inputField);
    }
    this._gadget.setAttribute("renaming", "false");
    this._gadget.setAttribute("focusMode", "ignore");
    this.g_IsRenaming = false;
    if(this.g_finishCallBackFunc)
    {
        var func = this.g_finishCallBackFunc;
        var context = this.g_finishCallBackContext;
        this.g_finishCallBackFunc = null; 
        this.g_finishCallBackContext = null;
        if(context)
        {
            func.call(context, this._gadget, saveInput);
        }
        else
        {
            func(this._gadget,saveInput); 
        }
    }
    this.g_IsDisabling = false;
}
component.prototype.getSelectBoxParent = function()
{
    var boxToInspect = this._gadget.parent;
    while(boxToInspect && boxToInspect.boxType != "select")
    {
        boxToInspect = boxToInspect.parent;
    }
    return boxToInspect;
}