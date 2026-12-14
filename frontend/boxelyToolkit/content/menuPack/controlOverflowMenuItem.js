/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/menuPack/controlOverflowMenuItem.js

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

 File Name:   controlOverflowMenuItem.js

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

function component(_gadget)
{
    this.m_referenceControl = null;
}
component.prototype.setControlReference = function(control)
{
    this.m_referenceControl = control;
    this.m_referenceControl.addDOMObject("spillover", this._gadget);
    this.createBinding(control, "id", "id", null, "oneWay");
    this.createBinding(control, "label", "label", null, "oneWay");
    this.createBinding(control, "value", "value", null, "oneWay");
    this.createBinding(control, "icon", "icon", null, "oneWay");
    this.createBinding(control, "disabled", "disabled", null, "oneWay");
    this.createBinding(control, "context", "context", null, "oneWay");
    this.createBinding(control, "selected", "selected", null, "twoWay");    
    this.createBinding(control, "collapsed", "collapsed", null, "oneWay");
    this.createBinding(control, "culled", "collapsed", "toolkit:not", "oneWay");
    var contentChild = control.firstContentChild;
    while(contentChild)
    {
        var clonedChild = contentChild.clone(true);
        if(clonedChild)
        {
            this._gadget.addChild(clonedChild, "descendantPart");
        }
        contentChild = contentChild.nextSibling;
    }
}
component.prototype.updateSelectableState = function()
{
    var selVal = "item";
    if (this.m_referenceControl != null)
    {
        if(this.m_referenceControl.getAttribute("culled") != "true")
        {
            selVal = "block";
        }        
    }
    this._gadget.setAttribute("selectableMode", selVal);
}
component.prototype.onCommanded = function()
{
    var targetBox = shell.currentEventTargetBox;
    var tag = "";
    if(targetBox)
    {
        tag = targetBox.tag;
    }
    if(this.m_referenceControl && tag == "controlOverflowMenuItem")
    {
        this.m_referenceControl.command();
    }
}
component.prototype.createBinding = function(srcBox, srcProperty, targetProperty, sourceTransformer, bindMethod)
{
    var theBinding = this._gadget.getDataBinding(targetProperty);
    if(theBinding)
    {
        theBinding.elementSource = srcBox;
        theBinding.path = srcProperty;
        theBinding.bindMethod = bindMethod;
        if(sourceTransformer)
        {
            theBinding.sourceTransformer = sourceTransformer;
        }
        theBinding.connect();
    }
}
component.prototype.onDestroyed = function()
{
    if(this.m_referenceControl)
    {
        this.m_referenceControl.removeDOMObject("spillover");
        this.m_referenceControl = null;
    }
}
component.prototype.getReferenceBox = function()
{
    return this.m_referenceControl;
}
