// Copyright 2020-2024 SICK AG. All rights reserved.
#pragma once

namespace genistream { namespace event {

/**
 * This is an object to handle subscriptions in RAII fashion, i.e., if you
 * subscribe to some kind of events you will receive notifications until the
 * object is destroyed, or the object you subscribed on is destroyed.
 */
class ISubscription
{
public:
  virtual ~ISubscription() = 0;
};

// The destructor is pure virtual to make this class abstract. Subclasses
// must override the destructor. However, the empty definition is needed in
// order to compile.
inline ISubscription::~ISubscription() = default;

}}
